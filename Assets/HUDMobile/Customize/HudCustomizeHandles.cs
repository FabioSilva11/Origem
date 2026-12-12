using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Origem.HudMobile.Customize
{
    /// <summary>
    /// Dono único do gesto nas alças de personalização.
    ///
    /// Toque preciso em multitoque: só UM dedo (pointerId) por vez comanda
    /// arrastar/redimensionar. Sem isto, um segundo dedo pousando noutra
    /// alça trocava a seleção no meio do arrasto do primeiro e os deltas
    /// dos dois dedos se misturavam (elemento pulando / resize com a base
    /// trocada). O segundo dedo é ignorado até soltar e tocar de novo —
    /// ele nunca herda o gesto quando o primeiro solta.
    ///
    /// A reivindicação nasce no PointerDown e morre no PointerUp/EndDrag/
    /// OnDisable da alça dona: fechar a personalização, desativar a alça
    /// ou trocar de cena no meio do gesto nunca deixa um dedo "preso"
    /// capturando toques do gameplay depois.
    /// </summary>
    internal static class HudHandlePointerClaim
    {
        private static MonoBehaviour s_Owner;
        private static int s_PointerId;
        // Geração da posse: muda a cada reivindicação/liberação real.
        // O seekbar usa isto p/ distinguir sincronização legítima
        // feita durante o gesto de outro dono (seleção trocada por
        // um dedo numa alça, que sincroniza a Opacidade no mesmo
        // despacho) do salto do dedo intruso que vem logo depois,
        // antes de qualquer Update/LateUpdate/willRender adotar o
        // valor sincronizado (ver HudSliderFeedback).
        private static int s_Generation;

        internal static int Generation => s_Generation;

        internal static MonoBehaviour ClaimOwner =>
            s_Owner == null ? null : s_Owner;

        internal static bool IsClaimedByOther(MonoBehaviour owner) =>
            s_Owner != null && !ReferenceEquals(s_Owner, owner);

        // Dedos que pousaram numa alça enquanto outro dedo já comandava
        // o gesto. Sem este registro eles HERDAVAM o gesto: o
        // PointerDown era recusado, mas se o primeiro dedo soltasse
        // antes de o segundo cruzar o limiar de arrasto, o OnBeginDrag
        // tardio do segundo reivindicava a alça livre e o elemento
        // saltava de uma vez todo o trecho desde o toque original.
        // Dedo rejeitado fica gasto até soltar: o caminho de reserva do
        // OnBeginDrag (alça ativada com o dedo já na tela) só vale para
        // dedo cujo PointerDown nunca passou por uma alça. Um
        // PointerDown novo limpa o registro antes de tentar — é um
        // toque fresco por definição, mesmo reusando o pointerId de um
        // dedo cujo PointerUp se perdeu (alça desativada no meio).
        private static readonly HashSet<int> s_RejectedPointers =
            new HashSet<int>();

        internal static void MarkRejected(int pointerId) =>
            s_RejectedPointers.Add(pointerId);

        internal static void ClearRejected(int pointerId) =>
            s_RejectedPointers.Remove(pointerId);

        internal static bool WasRejected(int pointerId) =>
            s_RejectedPointers.Contains(pointerId);

        internal static bool TryClaim(MonoBehaviour owner, int pointerId)
        {
            if (s_Owner == null ||
                (ReferenceEquals(s_Owner, owner) && s_PointerId == pointerId))
            {
                if (!ReferenceEquals(s_Owner, owner) ||
                    s_PointerId != pointerId)
                    s_Generation++;
                s_Owner = owner;
                s_PointerId = pointerId;
                return true;
            }
            return false;
        }

        internal static bool IsClaimedBy(MonoBehaviour owner, int pointerId)
        {
            return ReferenceEquals(s_Owner, owner) &&
                   s_PointerId == pointerId;
        }

        internal static void Release(MonoBehaviour owner, int pointerId)
        {
            if (IsClaimedBy(owner, pointerId))
            {
                s_Owner = null;
                s_Generation++;
            }
        }

        internal static void Release(MonoBehaviour owner)
        {
            if (ReferenceEquals(s_Owner, owner))
            {
                s_Owner = null;
                s_Generation++;
            }
        }

        // Dono interrompido por desativação (fechar o editor, morte
        // escondendo o elemento, seleção trocada escondendo o grip):
        // solta a reivindicação E gasta o dedo. Só soltar deixava o
        // gesto atravessar o fechar/reabrir: dedo que só tinha
        // pousado (ainda sem cruzar o limiar de arrasto) quando o
        // editor fechou, com o editor reaberto pelo outro dedo e ele
        // ainda na tela, cruzava o limiar e o OnBeginDrag de reserva
        // reivindicava a alça livre ancorando no pressPosition de
        // antes do fechamento — o elemento saltava todo o trecho e
        // arrastava/redimensionava sem toque novo. Gasto até soltar
        // e tocar de novo, como o dono do seekbar no OnDisable dele
        // e como o dedo rejeitado; um PointerDown novo limpa o
        // registro (toque fresco, mesmo reusando o pointerId).
        internal static void ReleaseSpent(MonoBehaviour owner)
        {
            if (ReferenceEquals(s_Owner, owner))
            {
                s_RejectedPointers.Add(s_PointerId);
                s_Owner = null;
                s_Generation++;
            }
        }

        /// <summary>
        /// Mira central nunca tem alça (ordem do Fabio): o catálogo já não
        /// a inclui e o controller já rejeita o id, mas a alça se recusa a
        /// existir para ela mesmo se um dia for construída por engano —
        /// sem selecionar, sem arrastar, sem redimensionar. O botão de
        /// mirar ("aim-button") NÃO entra aqui: ele é um controle comum,
        /// personalizável como os outros.
        ///
        /// Mesma regra do catálogo/controller, sem ficar atrás dela:
        /// termo inequívoco colado no texto só-alfanumérico
        /// (crosshair/reticle/reticulo/reticula/aimpoint/gunsight/
        /// ironsight — separador e camelCase não disfarçam:
        /// "cross-hair", "CrossHair", "crosshaircontainer",
        /// "reticulocentral", "retícula", "aim-point"), "mira"/"mirinh"
        /// no texto plano depois de tirar as palavras do botão
        /// ("mi-ra"/"mi-rinha" também colam para a mira; "mirar"/
        /// "mirada"/"admirar" não), token inteiro (separado por
        /// não-alfanumérico e por camelCase, sem caixa nem acento)
        /// mira(s)/sight(s) e token começando por "mira" fora da
        /// whitelist do botão ("mirinha", "miracentral"), com sufixo
        /// numérico ignorado ("mira2"). Versões anteriores ficaram
        /// atrás do controller: sem aimpoint/prefixo "mira", depois
        /// sem o "mira" plano nem o token "sight" — "aimpoint"/
        /// "mirinha"/"reticulocentral"/"mi-ra"/"iron-sight" passavam
        /// aqui e a alça nascia capturando toque como zona morta (o
        /// controller recusava selecionar/arrastar/redimensionar, mas
        /// o dedo ficava preso nela e a reivindicação bloqueava as
        /// alças de verdade). Idem os disfarces de grafia que o
        /// controller/loja já desfaziam e aqui não: largura cheia
        /// ("Ｃrosshair"/"ＭＩＲＡ"), homóglifo cirílico/grego
        /// ("mirа"/"αimpoint"), letra matemática ("𝐦𝐢𝐫𝐚") e
        /// letra sem decomposição ("mırinha") passavam e a alça
        /// nascia como a mesma zona morta — NormalizeIdText tira o
        /// disfarce antes de qualquer comparação. Auditoria seguinte
        /// achou os que ainda passavam: homóglifo pré-composto com
        /// acento ("mїra"/"άimpoint"/"mίra" — o FormKD decompõe p/
        /// і/α/ι DEPOIS do mapa de homóglifos, então o mapa roda de
        /// novo sobre o texto decomposto), homóglifo visual fora da
        /// tabela ("мira"/"miгa"/"ѕight"/"crossнair"/"reтicle"/
        /// "ϲrosshair"), small caps/IPA ("ᴍɪʀᴀ"/"ᴄrosshair"/
        /// "mirɑ"/"ɡunsight") e "sight" partido por separador
        /// ("si-ght"/"sigh-t" — os outros termos colam no texto
        /// plano, mas "sight" só valia como token inteiro p/
        /// "insight" passar; agora a concatenação de tokens
        /// vizinhos que forma sight/sights também é a mira).
        /// Auditoria seguinte: homóglifo com barra/anzol que o FormKD
        /// não decompõe ("crossħair"/"reŧicle"/"ʃight"/"crɔsshair"/
        /// "aimpoiŋt"/"gʊnsight"/"mirɒ"), palochka cirílica
        /// ("mӏra"), letras Lisu de desenho latino ("ꓟira"/
        /// "ꓚrosshair"/"ꓢight") e letra suplementar cercada/
        /// quadrada/regional ("🇲ira"/"🄲rosshair" — par de
        /// surrogates que o FormKD do Mono não desfaz) também
        /// passavam e a alça nascia como a mesma zona morta.
        /// "aim-button"/"mirar"/"mirando"/"mirada"/"BotaoMirar" (o
        /// BOTÃO de mirar) continuam passando pela whitelist.
        /// Auditoria seguinte (alinhamento com o HudLayoutStore, que
        /// já barrava e as alças não): leet de dígito/símbolo
        /// ("m1ra"/"cr0sshair"/"$ight"/"mir@"/"aimpoin+"/
        /// "6unsight"), dígito/símbolo inserido no meio do termo
        /// ("cross2hair"/"mi2ra"/"mi1ra"/"cro0sshair"), "reticule"
        /// (alias legado da loja), "sight" partido com leet
        /// ("s1-ght"/"si-ght1"), μ valendo "m" ("μira"; aqui virava
        /// só "u") e υ valendo "u" ("gυnsight"; aqui virava "y"),
        /// λ/п/armênio (ա/Հ/Ս/Օ) e dígito de outro sistema/cercado
        /// ("m١ra"/"m①ra"/"m𝟏ra") passavam e a alça nascia como a
        /// mesma zona morta. A regra abaixo é a da loja (token +
        /// texto colado + só-letras, com as duas leituras de μ/υ),
        /// sem perder os homóglifos que só as alças tinham.
        /// Auditoria seguinte (alinhamento com o controller, que
        /// já barrava e as alças não): símbolo leet fora do mapa
        /// primário ("(rosshair"/"cross#air"/"retic£e"), dígito/
        /// símbolo de duas leituras ("retic1e"/"retic7e"), homóglifo
        /// ambíguo de leitura única aqui ("miрa"/"сight"/
        /// "crossхair"/"гunsight"/"crσsshair"/"մira"/"mиra"/
        /// "gуnsight"), Cherokee/modificadora/sobrescrita/subscrita/
        /// numeral romano ("Ꮇira"/"ᵐira"/"ₘira"/"Ⅿira") e letra
        /// cercada do BMP ("ⓜira") passavam e a alça nascia como a
        /// mesma zona morta. A varredura alias (AliasHasCrosshairTerm)
        /// soma a leitura ambígua sem escolher uma antes, e o
        /// normalizador ganhou os mapas que faltavam.
        /// Auditoria seguinte (alinhamento com controller/loja/
        /// módulo/catálogo): "xhair" colado ("xhair"/"crosxhair"/
        /// "×hair" — os outros barravam, aqui a alça nascia como
        /// zona morta), símbolo leet duplicado/inserido no alias
        /// ("m!!ra" do "m‼ra" decomposto, "crossha!!r": o alias
        /// estrito 1:1 quebrava e o controller já pulava o
        /// símbolo separador), símbolo da loja ("{rosshair"/
        /// "mir^"/"~ight"/"m/ra"), "sight" após dígito disfarce
        /// ("in0sight"/"ins5ight": a fronteira letra↔dígito do
        /// controller separava o token e aqui o dígito leet
        /// grudava tudo num token só), dígito parentesado/
        /// duplamente cercado ("m⑴ra"/"mir⓸"/"sigh⓻") e leitura
        /// ambígua que aqui era única ("ɣunsight" ɣ=g, "gиnsight"
        /// и=u, "aimpոint" ո=o, "sigηt" η=h) passavam idem.
        /// Auditoria seguinte (alinhamento com controller/loja/
        /// fachada): os 9 sinônimos que os vizinhos já barravam
        /// como termo colado — ponto central ("aimdot"/
        /// "centerdot"/"centredot"), retículo ("graticule"/
        /// "graticula"), fios ("crosswire"), "sightline" e
        /// "mirilla" (ES)/"mirino" (IT) — não existiam aqui em
        /// nenhuma das três leituras (alias/plano/token exato),
        /// então "aim-dot"/"AimDot"/"a1mdot"/"aim2dot" idem
        /// nasciam como zona morta. Entraram nas três, na mesma
        /// forma dos vizinhos: colado (separador/camelCase não
        /// disfarçam), leet substituído e dígito/símbolo inserido
        /// pelas leituras que o arquivo já tinha. "aim-button"/
        /// "AimButton"/"mirar"/"insight"/"oversight"/"minimap"
        /// continuam passando: nenhum contém sinônimo colado
        /// ("sightline" exige o "line" — "insight" não cai).
        /// Auditoria seguinte (alinhamento com catálogo/loja/
        /// controller/módulo): "scope"/"optic"/"reddot" também
        /// não existiam aqui — "scope"/"player-scope"/"sco-pe"/
        /// "ScopeButton"/"optic"/"op-tic"/"OpticSlot"/"red-dot"/
        /// "RedDot"/"r3dd0t" nasciam como a mesma zona morta.
        /// Entraram na forma dos vizinhos: "reddot" colado
        /// (inequívoco), "scope"/"optic" só token inteiro
        /// (scope/scopes/scoped, optic/optics), partido entre
        /// tokens vizinhos ou colado nos compostos de HUD
        /// (scope/optic + bar/button/icon/slot/panel/menu/card)
        /// — o termo solto no texto plano pegaria "escopeta"/
        /// "telescope"/"microscope"/"optical", que passam, como
        /// "aim-button"/"mirar"/"insight".
        /// </summary>
        // Únicas palavras com "mira" permitidas: o BOTÃO de mirar e
        // derivados (mesma whitelist da loja). Da mais longa p/ a
        // mais curta: a remoção no texto plano não pode comer um
        // prefixo e deixar resto que vire "mira".
        private static readonly string[] MiraWhitelist =
        {
            "mirando", "mirantes", "miradores", "miradas",
            "mirante", "mirador", "mirada", "mirar",
        };

        internal static bool IsCrosshairId(string elementId)
        {
            if (string.IsNullOrEmpty(elementId)) return false;
            string normalized = NormalizeIdText(elementId);
            // Varredura alias (mesma do controller): símbolo leet
            // fora do mapa primário ("(rosshair"/"cross#air"/
            // "retic£e"), dígito/símbolo com duas leituras
            // ("retic1e"/"retic7e": 1/7 valem l, não só i/t) e
            // homóglifo ambíguo preservado como sentinela
            // ("miрa" р=r, "сight" с=s, "crossхair" х=h,
            // "гunsight" г=g, "crσsshair" σ=o, "մira" մ=m,
            // "mиra" и=i) — escolher uma leitura só deixava a
            // outra grafia nascer como zona morta. Só ADICIONA
            // detecção sobre o pipeline abaixo.
            if (AliasHasCrosshairTerm(normalized)) return true;
            // μ/υ ambíguos: NormalizeIdText os preserva como
            // sentinela p/ as duas leituras serem testadas (μ=m em
            // "μira" e u em "gμnsight"; υ=u em "gυnsight" e y na
            // grafia grega comum). Sem isto um dos dois escapava.
            bool mu = normalized.IndexOf('\u03BC') >= 0;
            bool upsilon = normalized.IndexOf('\u03C5') >= 0;
            if (!mu && !upsilon) return HasCrosshairToken(normalized);
            string[] muReadings = mu
                ? new[] { "m", "u" } : new[] { string.Empty };
            string[] upsilonReadings = upsilon
                ? new[] { "u", "y" } : new[] { string.Empty };
            foreach (string muReading in muReadings)
                foreach (string upsilonReading in upsilonReadings)
                {
                    string candidate = normalized;
                    if (mu)
                        candidate = candidate.Replace('\u03BC', muReading[0]);
                    if (upsilon)
                        candidate =
                            candidate.Replace('\u03C5', upsilonReading[0]);
                    if (HasCrosshairToken(candidate)) return true;
                }
            return false;
        }

        /// <summary>
        /// Mesma regra de token da loja (HudLayoutStore), sem ficar
        /// atrás dela: token inteiro (separado por não-alfanumérico,
        /// camelCase e letra↔dígito, sem caixa nem acento)
        /// crosshair(s)/reticle(s)/reticulo(s)/reticula(s)/
        /// reticule(s)/mira(s)/aimpoint/gunsight(s)/ironsight(s)/
        /// sight(s) e os sinônimos aimdot(s)/centerdot(s)/
        /// centredot(s)/graticule(s)/graticula(s)/crosswire(s)/
        /// sightline(s)/mirilla(s)/mirino(s)/reddot(s) e token
        /// inteiro scope/scopes/scoped/optic/optics — "sight"/
        /// "scope"/"optic" só inteiros ("insight"/"escopeta"/
        /// "telescope"/"optical" passam) —, token
        /// começando por "mira"/"mirinh" fora da whitelist do botão
        /// ("mirinha", "miracentral", "mira2"), termo inequívoco
        /// colado entre separadores ou num token maior ("cross-hair",
        /// "CrossHair", "crosshaircontainer", "aim-point",
        /// "gun-sight", "mi-ra", "red-dot", compostos
        /// "scopebutton"/"opticcard": comparados no texto
        /// só-alfanumérico; "scope"/"optic" soltos NÃO colam),
        /// "sight"/"scope"/"optic" partidos entre tokens vizinhos
        /// ("si-ght", "s1-ght", "si-ght1", "si-2-ght", "sco-pe",
        /// "op-tic") e
        /// dígito/símbolo inserido no meio do termo ("cross2hair",
        /// "mi2ra", "mi1ra", "cro0sshair": texto só-letras). Dígito
        /// disfarçado de letra conta como a letra (0=o, 1=i, 3=e,
        /// 4=a, 5=s, 6/9=g, 7=t: "m1ra"/"cr0sshair"/"guns1ght"/
        /// "51ght" não furam), idem símbolo leet (@=a, $=s, !=i,
        /// |=i, +=t, €=e: "mir@"/"$ight"/"aimpoin+"), mas
        /// dígito/símbolo no FIM do token é sufixo, não letra:
        /// "sight1"/"sight!" são a mira e "mirar1"/"mirada1"
        /// continuam o BOTÃO. "aim-button"/"mirar"/"BotaoMirar" e
        /// ids estáveis como "minimap" não casam.
        /// </summary>
        private static bool HasCrosshairToken(string normalized)
        {
            var token = new StringBuilder();
            var glued = new StringBuilder();
            // Só letras, sem dígito/símbolo nenhum: dígito/símbolo
            // leet INSERIDO no meio ("mi1ra", "mi!ra", "cro0sshair")
            // virava letra a mais na forma leet ("miira") e o termo
            // sumia; sem eles o termo volta. A forma leet continua
            // valendo p/ substituição ("m1ra" -> "mira" lá, "mra"
            // aqui) — as duas leituras são testadas.
            var lettersOnly = new StringBuilder();
            // Formas leet dos tokens p/ o "sight" partido: cheia
            // ("s1" -> "si") e sem o sufixo dígito/símbolo
            // ("ght1" -> "ght"). Token só de dígitos ("2" em
            // "si-2-ght") não entra: não separa os vizinhos.
            var tokensFull = new List<string>();
            var tokensStripped = new List<string>();
            bool prevDigit = false;
            for (int i = 0; i <= normalized.Length; i++)
            {
                char c = i < normalized.Length ? normalized[i] : '\0';
                bool alnum = i < normalized.Length &&
                    char.IsLetterOrDigit(c);
                bool symbol = i < normalized.Length &&
                    LeetSymbol(c) != '\0';
                bool tokenChar = alnum || symbol;
                // Dígito-disfarce é letra p/ token e p/ texto colado;
                // só dígito sem letra correspondente (2/8) separa
                // letra↔dígito ("mira2" continua token "mira").
                bool digit = alnum && char.IsDigit(c) &&
                    LeetLetter(c) == '\0';
                bool boundary = !tokenChar ||
                    (token.Length > 0 &&
                     ((char.IsUpper(c) &&
                       (char.IsLower(normalized[i - 1]) ||
                        char.IsDigit(normalized[i - 1]) ||
                        (char.IsUpper(normalized[i - 1]) &&
                         i + 1 < normalized.Length &&
                         char.IsLower(normalized[i + 1])))) ||
                      digit != prevDigit));
                if (boundary && token.Length > 0)
                {
                    if (FlushCrosshairToken(token.ToString(),
                            tokensFull, tokensStripped))
                        return true;
                    token.Length = 0;
                }
                if (tokenChar)
                {
                    token.Append(c);
                    glued.Append(LeetConvert(c));
                    prevDigit = digit;
                }
                if (i < normalized.Length && char.IsLetter(c))
                    lettersOnly.Append(NormalizeIdChar(c));
            }
            // "sight"/"scope"/"optic" partidos por separador/
            // camelCase/dígito ("si-ght", "siGht", "s1-ght",
            // "si-ght1", "si-2-ght", "sco-pe", "op-tic", "sc0-pe"):
            // concatenação de tokens vizinhos formando o termo
            // (sight/sights, scope/scopes/scoped, optic/optics)
            // é a mira. Começar num token e terminar noutro separa
            // isto de "insight"/"oversight"/"escopeta"/"telescope"/
            // "optical" (termo dentro de um token só) e de
            // "ins-ight"/"e-scopeta" (a junção não é o termo).
            for (int i = 0; i < tokensFull.Count; i++)
            {
                string joined = tokensFull[i];
                for (int j = i + 1;
                     j < tokensFull.Count && joined.Length < 6; j++)
                {
                    if (IsSplitCrosshairTerm(joined + tokensStripped[j]) ||
                        IsSplitCrosshairTerm(joined + tokensFull[j]))
                        return true;
                    joined += tokensFull[j];
                }
            }
            string flat = glued.ToString();
            if (GluedHasCrosshairTerm(flat)) return true;
            // Dígito/símbolo inserido no meio ("cross2hair",
            // "mi2ra", "mi1ra", "cro0sshair", "ret2icle"): sem
            // dígito/símbolo nenhum o termo volta a aparecer colado.
            if (GluedHasCrosshairTerm(lettersOnly.ToString()))
                return true;
            // Dígito inserido no meio ("cross2hair", "mi2ra",
            // "ret2icle", "aim2point"): sem os dígitos que não são
            // disfarce de letra (2/6/8/9; os outros já viraram
            // letra no leet) o termo volta a aparecer colado.
            var noDigit = new StringBuilder(flat.Length);
            foreach (char c in flat)
                if (c != '2' && c != '6' && c != '8' && c != '9')
                    noDigit.Append(c);
            return noDigit.Length != flat.Length &&
                   GluedHasCrosshairTerm(noDigit.ToString());
        }

        // Termos que só valem inteiros/partidos (nunca colados
        // soltos, p/ insight/escopeta/telescope/optical passarem).
        private static bool IsSplitCrosshairTerm(string word)
        {
            switch (word)
            {
                case "sight": case "sights":
                case "scope": case "scopes": case "scoped":
                case "optic": case "optics":
                    return true;
                default:
                    return false;
            }
        }

        // Termos inequívocos colados p/ a varredura alias (os
        // mesmos de GluedHasCrosshairTerm, sem mira/mirinh, que
        // têm whitelist, e sem sight/scope/optic soltos, que só
        // valem como token inteiro/partido).
        private static readonly string[] AliasGluedTerms =
        {
            "crosshair", "reticle", "reticulo", "reticula",
            "reticule", "aimpoint", "gunsight", "ironsight",
            "xhair",
            // Sinônimos dos vizinhos (controller/loja/fachada):
            // ponto central, retículo, fios, sightline e
            // mirilla (ES)/mirino (IT) — termo colado idem.
            "aimdot", "centerdot", "centredot",
            "graticule", "graticula", "crosswire",
            "sightline", "mirilla", "mirino",
            // Red-dot colado é inequívoco; scope/optic colados
            // só nos compostos de HUD dos vizinhos (o termo solto
            // pegaria escopeta/telescope/optical).
            "reddot",
            "scopebar", "scopebutton", "scopeicon", "scopeslot",
            "scopepanel", "scopemenu", "scopecard",
            "opticbar", "opticbutton", "opticicon", "opticslot",
            "opticpanel", "opticmenu", "opticcard",
        };

        /// <summary>
        /// Varredura alias sobre o texto normalizado (sentinelas
        /// ambíguas preservadas, dígito/símbolo leet crus): termo
        /// inequívoco colado, "mira"/"mirinh" fora da whitelist do
        /// botão e "sight(s)" como token inteiro ou partido entre
        /// tokens vizinhos — cada caractere pode valer qualquer
        /// uma das letras que ele imita (CharMatchesAlias), então
        /// nenhuma leitura precisa ser escolhida antes. "insight"
        /// (sight dentro de um token só) e "mirar"/"admirar"/
        /// "m1rar" (mira coberta pela whitelist no mesmo ponto)
        /// continuam passando.
        /// </summary>
        private static bool AliasHasCrosshairTerm(string normalized)
        {
            var flat = new StringBuilder(normalized.Length);
            var tokens = new List<string>();
            var token = new StringBuilder();
            for (int i = 0; i <= normalized.Length; i++)
            {
                char c = i < normalized.Length ? normalized[i] : '\0';
                bool tokenChar = i < normalized.Length &&
                    (char.IsLetterOrDigit(c) || IsAliasLeetSymbol(c));
                bool boundary = !tokenChar ||
                    (token.Length > 0 && char.IsUpper(c) &&
                     (char.IsLower(normalized[i - 1]) ||
                      char.IsDigit(normalized[i - 1]) ||
                      (char.IsUpper(normalized[i - 1]) &&
                       i + 1 < normalized.Length &&
                       char.IsLower(normalized[i + 1]))));
                if (boundary && token.Length > 0)
                {
                    tokens.Add(token.ToString());
                    token.Length = 0;
                }
                if (!tokenChar) continue;
                char flatChar = char.IsLetter(c)
                    ? NormalizeIdChar(c) : c;
                token.Append(flatChar);
                flat.Append(flatChar);
            }
            string glued = flat.ToString();
            foreach (string term in AliasGluedTerms)
                for (int start = 0; start < glued.Length; start++)
                    if (MatchAliasAtSkippingSymbols(glued, start, term))
                        return true;
            for (int start = 0; start < glued.Length; start++)
            {
                if (MatchAliasAtSkippingSymbols(glued, start, "mirinh"))
                    return true;
                if (!MatchAliasAtSkippingSymbols(glued, start, "mira"))
                    continue;
                bool covered = false;
                foreach (string allowed in MiraWhitelist)
                    // Cobertura só estrita: símbolo inserido na
                    // palavra permitida ("m|irar"/"mir|ada") não é
                    // o botão — id real dele é "aim-button"/
                    // "BotaoMirar", sem símbolo — e o controller
                    // já barrava; pular o símbolo aqui ressuscitava
                    // a alça como zona morta. Disfarce que VALE a
                    // letra ("m1rar"/"mir@r") continua coberto.
                    if (MatchAliasAt(glued, start, allowed))
                    {
                        covered = true;
                        break;
                    }
                if (!covered) return true;
            }
            // "sight"/"scope"/"optic" só token inteiro/partido
            // (nunca colados soltos, p/ "insight"/"escopeta"/
            // "telescope"/"optical" passarem), com sufixo dígito/
            // símbolo ignorado ("sight1"/"si-ght1"/"scope2"/
            // "sco-pe2") e leitura alias ("σight"/"sиght"/
            // "σi-ght"/"sc0pe"/"op-tic").
            if (AliasTokensMatchSplit(tokens)) return true;
            // Símbolo leet também pode ser só o separador entre os
            // pedaços ("si-+ght"/"s-+ight"/"si-#ght"/"s1-+ght"):
            // como caractere de token ele grudava no pedaço
            // seguinte ("+ght") e a junção nunca formava "sight"
            // — o controller já partia os tokens nos símbolos e
            // as alças ficavam atrás, nascendo como zona morta.
            // Segunda leitura partindo nos símbolos; "ins-+ight"
            // continua passando (a junção é "insight").
            var splitTokens = new List<string>();
            foreach (string t in tokens)
            {
                var piece = new StringBuilder();
                foreach (char c in t)
                {
                    if (IsAliasLeetSymbol(c))
                    {
                        if (piece.Length > 0)
                        {
                            splitTokens.Add(piece.ToString());
                            piece.Length = 0;
                        }
                    }
                    else piece.Append(c);
                }
                if (piece.Length > 0)
                    splitTokens.Add(piece.ToString());
            }
            // Sem exigir contagem diferente: "si-+ght" tem 2
            // tokens e 2 pedaços — exigir diferença deixava
            // justamente essa grafia escapar.
            if (AliasTokensMatchSplit(splitTokens)) return true;
            // Token só de dígitos entre os pedaços não separa os
            // vizinhos ("si-+2+-ght", como o "si-2-ght" da leitura
            // principal): idem nas duas leituras acima.
            if (AliasTokensMatchSplitWithoutDigitTokens(tokens) ||
                AliasTokensMatchSplitWithoutDigitTokens(splitTokens))
                return true;
            // Fronteira letra↔dígito também separa o "sight"
            // ("in0sight"/"over9sight"/"ins5ight", em que o 5 é o
            // s): o token principal guarda o dígito leet grudado
            // (p/ "51ght" valer inteiro) e a junção nunca isolava
            // o sight — o controller já partia em todo dígito.
            // "insight"/"ins1ght" continuam passando: a junção é
            // "insight"/"insght", nunca "sight".
            var digitSplitTokens = new List<string>();
            foreach (string tokenText in tokens)
            {
                var piece = new StringBuilder();
                bool pieceDigit = false;
                foreach (char c in tokenText)
                {
                    bool digit = char.IsDigit(c);
                    if (piece.Length > 0 && digit != pieceDigit)
                    {
                        digitSplitTokens.Add(piece.ToString());
                        piece.Length = 0;
                    }
                    piece.Append(c);
                    pieceDigit = digit;
                }
                if (piece.Length > 0)
                    digitSplitTokens.Add(piece.ToString());
            }
            return AliasTokensMatchSplit(digitSplitTokens) ||
                   AliasTokensMatchSplitWithoutDigitTokens(
                       digitSplitTokens);
        }

        private static bool AliasTokensMatchSplit(List<string> tokens)
        {
            for (int i = 0; i < tokens.Count; i++)
            {
                string joined = tokens[i];
                if (AliasEqualsSplitTerm(joined)) return true;
                for (int j = i + 1;
                     j < tokens.Count && joined.Length < 6; j++)
                {
                    if (AliasEqualsSplitTerm(joined + tokens[j]) ||
                        AliasEqualsSplitTerm(joined +
                            StripAliasSuffix(tokens[j])))
                        return true;
                    joined += tokens[j];
                }
            }
            return false;
        }

        private static bool AliasTokensMatchSplitWithoutDigitTokens(
            List<string> tokens)
        {
            var letterTokens = new List<string>();
            foreach (string t in tokens)
            {
                bool hasLetter = false;
                foreach (char c in t)
                    if (char.IsLetter(c)) hasLetter = true;
                if (hasLetter) letterTokens.Add(t);
            }
            return letterTokens.Count != tokens.Count &&
                   AliasTokensMatchSplit(letterTokens);
        }

        private static readonly string[] AliasSplitTerms =
        {
            "sight", "sights", "scope", "scopes", "scoped",
            "optic", "optics",
        };

        private static bool AliasEqualsSplitTerm(string token)
        {
            string stripped = StripAliasSuffix(token);
            foreach (string term in AliasSplitTerms)
                if (AliasEquals(token, term) ||
                    AliasEquals(stripped, term))
                    return true;
            return false;
        }

        private static string StripAliasSuffix(string token)
        {
            int end = token.Length;
            while (end > 0 && (char.IsDigit(token[end - 1]) ||
                   IsAliasLeetSymbol(token[end - 1])))
                end--;
            return end == token.Length
                ? token : token.Substring(0, end);
        }

        private static bool AliasEquals(string token, string term)
        {
            return token.Length == term.Length &&
                   MatchAliasAt(token, 0, term);
        }

        private static bool MatchAliasAt(string text, int start,
            string term)
        {
            if (start + term.Length > text.Length) return false;
            for (int i = 0; i < term.Length; i++)
                if (!CharMatchesAlias(text[start + i], term[i]))
                    return false;
            return true;
        }

        // Termo colado com símbolo leet podendo ser só separador
        // pulado (mesma leitura do controller): "cross+hair" o +
        // separa, "mir@" o @ é o a, e duplicado um vale a letra
        // e o outro some ("m!!ra"/"crossha!!r" — o estrito 1:1
        // quebrava o termo e a alça nascia como zona morta).
        // Conjunto de posições, sem recursão exponencial em id
        // cheio de símbolos. Só p/ termo colado/mira: o "sight"
        // de token continua estrito (AliasEquals, com tamanho),
        // senão "sightseeing" cairia pelo prefixo.
        private static bool MatchAliasAtSkippingSymbols(string text,
            int start, string term)
        {
            var positions = new HashSet<int> { start };
            foreach (char termChar in term)
            {
                var next = new HashSet<int>();
                foreach (int pos in positions)
                {
                    for (int p = pos; p < text.Length; p++)
                    {
                        if (CharMatchesAlias(text[p], termChar))
                            next.Add(p + 1);
                        if (!IsAliasLeetSymbol(text[p])) break;
                    }
                }
                if (next.Count == 0) return false;
                positions = next;
            }
            return positions.Count > 0;
        }

        private static bool IsAliasLeetSymbol(char c)
        {
            switch (c)
            {
                case '@': case '$': case '!': case '+':
                case '{': case '[': case '^': case '~':
                case '/': case '\\':
                case '\u20AC': case '|': case '(': case '<':
                case '#': case '\u00A3': case '\u00A2':
                case '\u00A5': case '\u00A7':
                // Símbolo com desenho de letra (©/®, letterlike
                // ℗/ℛ/℡/ℼ e moeda ₡/₥/₦/₧/₨/₪/₮/₱/₲/₳/₵/₷/₹/₺/
                // ₼/₽/₾/₿): o FormKD do Mono não desfaz nenhum e,
                // fora da tabela, ele era descartado do texto
                // plano e o termo quebrava ("©rosshair"/"mi®a"/
                // "₥ira"/"aim₧oint" nasciam como zona morta).
                // Como símbolo leet ele vale a letra no alias E
                // pode ser só separador na leitura partida do
                // "sight" — mapear p/ letra no normalizador
                // perderia a segunda leitura.
                case '\u00A9': case '\u00AE':
                case '\u2117': case '\u211B': case '\u211C':
                case '\u211D': case '\u2121': case '\u213C':
                case '\u20A1': case '\u20A2': case '\u20A3':
                case '\u20A4': case '\u20A5': case '\u20A6':
                case '\u20A7': case '\u20A8': case '\u20A9':
                case '\u20AA': case '\u20AB': case '\u20AD':
                case '\u20AE': case '\u20B1': case '\u20B2':
                case '\u20B3': case '\u20B5': case '\u20B7':
                case '\u20B8': case '\u20B9': case '\u20BA':
                case '\u20BC': case '\u20BD': case '\u20BE':
                case '\u20BF': case '\u00B0': case '\u00D7':
                case '\u2715': case '\u2716': case '\u2573':
                case '\u2717': case '\u2718': case '\u212E':
                case '\u2139': case '\uE000': case '\uE001':
                case '\uE002':
                    return true;
                default:
                    return false;
            }
        }

        // O caractere (normalizado, sentinela ambígua ou
        // dígito/símbolo cru) pode ser a letra do termo: ele
        // mesmo, disfarce leet dela, ou homóglifo que imita duas
        // latinas (mesma tabela do controller).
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
                case '{': case '[': return termChar == 'c';
                case '^': return termChar == 'a';
                case '~': return termChar == 's';
                case '/': case '\\':
                    return termChar == 'i' || termChar == 'l';
                case '\u0263': // ɣ/Ɣ
                    return termChar == 'r' || termChar == 'g';
                case '\u03B7': // η/Η
                    return termChar == 'h' || termChar == 'n';
                case '\u00A3': case '\u20A4': case '\u20BE':
                    return termChar == 'l';
                case '\u00A5': return termChar == 'y';
                case '\u00A9': case '\u20A1': case '\u20A2':
                case '\u20B5':
                    return termChar == 'c';
                case '\u00AE': case '\u211B': case '\u211C':
                case '\u211D': case '\u20A8': case '\u20B9':
                    return termChar == 'r';
                case '\u2117': case '\u20A7': case '\u20B1':
                    return termChar == 'p';
                case '\u213C': // ℼ pi: p de aimpoint, o de crosshair
                    return termChar == 'p' || termChar == 'o';
                case '\u20BD': // ₽: p e r
                    return termChar == 'p' || termChar == 'r';
                case '\u2121': case '\u20AE': case '\u20B8':
                case '\u20BA':
                    return termChar == 't';
                case '\u20A3': return termChar == 'f';
                case '\u20A5': case '\u20BC':
                    return termChar == 'm';
                case '\u20A6': return termChar == 'n';
                case '\u20A9': return termChar == 'w';
                case '\u20AA': case '\u20B7':
                    return termChar == 's';
                case '\u20AB': return termChar == 'd';
                case '\u20AD': return termChar == 'k';
                case '\u20B2': return termChar == 'g';
                case '\u20B3': return termChar == 'a';
                case '\u20BF': return termChar == 'b';
                case '\u00B0': return termChar == 'o';
                case '\u00D7': case '\u2715': case '\u2716':
                case '\u2573': case '\u2717': case '\u2718':
                    return termChar == 'x';
                case '\u212E': return termChar == 'e';
                case '\u2139': return termChar == 'i' || termChar == 'l';
                case '\uE000': return termChar == 'x';
                case '\uE001': return termChar == 'p' || termChar == 'o';
                case '\uE002': // Λ: a de "mirΛ", l de "reticΛe"
                    return termChar == 'a' || termChar == 'l';
                case '\u03C6': // φ/ф sentinela: o e p
                    return termChar == 'o' || termChar == 'p';
                case '\u03BC': // μ
                    return termChar == 'm' || termChar == 'u';
                case '\u03C5': case '\u0443': // υ / у
                    return termChar == 'u' || termChar == 'y';
                case '\u0440': case '\u03C1': // р / ρ
                    return termChar == 'p' || termChar == 'r';
                case '\u0441': // с / ς / ϲ
                    return termChar == 'c' || termChar == 's';
                case '\u0445': case '\u03C7': // х / χ
                    return termChar == 'x' || termChar == 'h';
                case '\u043D': // н
                    return termChar == 'h' || termChar == 'n';
                case '\u03BD': // ν
                    return termChar == 'v' || termChar == 'n';
                case '\u0438': // и (itálico imita u)
                    return termChar == 'i' || termChar == 'n' ||
                           termChar == 'u';
                case '\u0433': // г
                    return termChar == 'r' || termChar == 'g';
                case '\u043B': // л
                    return termChar == 'l' || termChar == 'n';
                case '\u03B3': // γ
                    return termChar == 'r' || termChar == 'y';
                case '\u03C3': // σ
                    return termChar == 'o' || termChar == 's';
                case '\u03C9': // ω
                    return termChar == 'w' || termChar == 'o';
                case '\u0578': // ո
                    return termChar == 'n' || termChar == 'u' ||
                           termChar == 'o';
                case '\u057D': // ս
                    return termChar == 'u' || termChar == 's';
                case '\u0574': // մ
                    return termChar == 'm' || termChar == 'u';
                default: return false;
            }
        }

        private static bool GluedHasCrosshairTerm(string flat)
        {
            if (flat.IndexOf("crosshair", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("reticle", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("reticulo", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("reticula", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("reticule", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("aimpoint", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("gunsight", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("ironsight", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("xhair", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("aimdot", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("centerdot", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("centredot", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("graticule", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("graticula", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("crosswire", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("sightline", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("mirilla", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("mirino", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("reddot", StringComparison.Ordinal) >= 0 ||
                // Scope/optic colados só nos compostos de HUD
                // (solto pegaria escopeta/telescope/optical).
                flat.IndexOf("scopebar", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("scopebutton", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("scopeicon", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("scopeslot", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("scopepanel", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("scopemenu", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("scopecard", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("opticbar", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("opticbutton", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("opticicon", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("opticslot", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("opticpanel", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("opticmenu", StringComparison.Ordinal) >= 0 ||
                flat.IndexOf("opticcard", StringComparison.Ordinal) >= 0)
                return true;
            // "mi-ra" idem, mas "mirar" (botão) contém "mira": tira
            // as palavras permitidas antes de procurar o resto.
            foreach (string allowed in MiraWhitelist)
                flat = flat.Replace(allowed, string.Empty);
            return flat.IndexOf("mira", StringComparison.Ordinal) >= 0 ||
                   flat.IndexOf("mirinh", StringComparison.Ordinal) >= 0;
        }

        // Avalia um token cru e registra as formas dele p/ o
        // "sight" partido. True se o token é a mira.
        private static bool FlushCrosshairToken(string raw,
            List<string> tokensFull, List<string> tokensStripped)
        {
            // Sufixo dígito/símbolo não muda o nome: "sight1"/
            // "sight!"/"mira2" são a mira e "mirar1" é o botão —
            // comparar só a forma leet cheia fazia "sight1" virar
            // "sighti" (escapava) e "mirar1" virar "mirari"
            // (prefixo "mira" fora da whitelist, barrado à toa).
            int end = raw.Length;
            while (end > 0 && (char.IsDigit(raw[end - 1]) ||
                   LeetSymbol(raw[end - 1]) != '\0'))
                end--;
            string stripped = LeetConvert(raw.Substring(0, end));
            string full = LeetConvert(raw);
            bool pureDigits = true;
            foreach (char c in raw)
                if (!char.IsDigit(c)) pureDigits = false;
            if (!pureDigits)
            {
                tokensFull.Add(full);
                tokensStripped.Add(stripped);
            }
            if (IsCrosshairWord(stripped)) return true;
            // Dígito/símbolo inserido DENTRO do token ("s1ight",
            // "si!ght", "m1ira"): só as letras do token formam o
            // termo exato. Exato, não contido: "insight" (sight
            // dentro de um token só) continua legítimo.
            var tokenLetters = new StringBuilder(raw.Length);
            foreach (char c in raw)
                if (char.IsLetter(c))
                    tokenLetters.Append(NormalizeIdChar(c));
            if (IsExactCrosshairWord(tokenLetters.ToString()))
                return true;
            // Dígito/símbolo disfarçado DENTRO do token ("s1ght",
            // "$ight", "m!ra", "mir@", "51ght"): a forma cheia
            // leet é o termo exato. Só exato, não prefixo: o
            // prefixo "mira" já foi julgado na forma sem sufixo
            // ("mirar1" não pode cair aqui como "mirari").
            return IsExactCrosshairWord(full);
        }

        private static string LeetConvert(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (char c in text) sb.Append(LeetConvert(c));
            return sb.ToString();
        }

        private static char LeetConvert(char c)
        {
            char leet = LeetLetter(c);
            if (leet != '\0') return leet;
            char symbol = LeetSymbol(c);
            if (symbol != '\0') return symbol;
            return NormalizeIdChar(c);
        }

        // Símbolo leet disfarçado de letra; '\0' p/ o resto (mesmo
        // mapa da loja). Nenhum id estável usa estes símbolos,
        // então o mapa não alcança elemento legítimo
        // ("aim-button" segue passando: o hífen não é símbolo
        // leet e "aimbutton" não é termo).
        private static char LeetSymbol(char c)
        {
            switch (c)
            {
                case '@': return 'a';
                case '$': return 's';
                case '!': return 'i';
                case '|': return 'i';
                case '+': return 't';
                case '\u20AC': return 'e';
                case '\u00A2': return 'c';
                case '\u00A7': return 's';
                case '(': case '<': return 'c';
                case '#': return 'h';
                case '{': case '[': return 'c';
                case '^': return 'a';
                case '~': return 's';
                case '/': case '\\': return 'i';
                case '\u00A3': case '\u20A4': case '\u20BE':
                    return 'l';
                case '\u00A5': return 'y';
                // ©/®/letterlike/moeda com desenho de letra
                // (mesma tabela do alias; ₽/ℼ ambíguos ficam com
                // a leitura primária aqui e as duas no alias).
                case '\u00A9': case '\u20A1': case '\u20A2':
                case '\u20B5':
                    return 'c';
                case '\u00AE': case '\u211B': case '\u211C':
                case '\u211D': case '\u20A8': case '\u20B9':
                    return 'r';
                case '\u2117': case '\u213C': case '\u20A7':
                case '\u20B1': case '\u20BD':
                    return 'p';
                case '\u2121': case '\u20AE': case '\u20B8':
                case '\u20BA':
                    return 't';
                case '\u20A3': return 'f';
                case '\u20A5': case '\u20BC': return 'm';
                case '\u20A6': return 'n';
                case '\u20A9': return 'w';
                case '\u20AA': case '\u20B7': return 's';
                case '\u20AB': return 'd';
                case '\u20AD': return 'k';
                case '\u20B2': return 'g';
                case '\u20B3': return 'a';
                case '\u20BF': return 'b';
                case '\u00B0': return 'o';
                case '\u00D7': case '\u2715': case '\u2716':
                case '\u2573': case '\u2717': case '\u2718':
                    return 'x';
                case '\u212E': return 'e';
                case '\u2139': return 'i';
                case '\uE000': return 'x';
                case '\uE001': return 'p';
                case '\uE002': return 'a';
                default: return '\0';
            }
        }

        // Dígito disfarçado de letra (mesmo mapa da loja, 6/9=g
        // incluído); '\0' p/ letra e p/ dígito sem disfarce (2/8).
        private static char LeetLetter(char c)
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

        private static bool IsExactCrosshairWord(string word)
        {
            switch (word)
            {
                case "crosshair": case "crosshairs":
                case "reticle": case "reticles":
                case "reticulo": case "reticulos":
                case "reticula": case "reticulas":
                case "reticule": case "reticules":
                case "mira": case "miras":
                case "mirinha": case "mirinhas":
                case "aimpoint":
                case "gunsight": case "gunsights":
                case "ironsight": case "ironsights":
                case "sight": case "sights":
                case "xhair": case "xhairs":
                case "aimdot": case "aimdots":
                case "centerdot": case "centerdots":
                case "centredot": case "centredots":
                case "graticule": case "graticules":
                case "graticula": case "graticulas":
                case "crosswire": case "crosswires":
                case "sightline": case "sightlines":
                case "mirilla": case "mirillas":
                case "mirino": case "mirinos":
                // Token inteiro só (escopeta/telescope/optical
                // não casam); reddot também colado, acima.
                case "scope": case "scopes": case "scoped":
                case "optic": case "optics":
                case "reddot": case "reddots":
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsCrosshairWord(string word)
        {
            if (IsExactCrosshairWord(word)) return true;
            // Mira colada sem fronteira ("miracentral"; diminutivo
            // "mirinha" troca o a por i): prefixo fora da whitelist
            // do botão é a mira. "minimap"/"minimapa" não casam.
            if (!word.StartsWith("mira", StringComparison.Ordinal) &&
                !word.StartsWith("mirinh", StringComparison.Ordinal))
                return false;
            foreach (string allowed in MiraWhitelist)
                if (word == allowed) return false;
            return true;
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

        /// <summary>
        /// Tira os disfarces de grafia antes de comparar (mesmo
        /// critério do controller/loja): largura cheia, zero-width/
        /// soft-hyphen, acento combinante, letras sem decomposição
        /// (ı, ø, æ...) e homóglifos cirílicos/gregos comuns.
        /// FormKD desfaz compatibilidade (cercadas, ligaduras) e
        /// decompõe o acento composto, que é removido em seguida.
        /// Letras/dígitos matemáticos (𝐦𝐢𝐫𝐚, plano suplementar)
        /// o FormKD do Mono NÃO decompõe, então os blocos de 52
        /// (A-Z/a-z por estilo) e de 10 (dígitos por estilo) são
        /// mapeados à mão pelo par de surrogates.
        /// </summary>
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
                    char math = SupplementaryAlphanumeric(cp);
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
                // Segunda passada do mapa: o FormKD decompõe o
                // homóglifo pré-composto com acento ("m\u0457ra" ->
                // "m\u0456ra", "\u03ACimpoint" -> "\u03B1impoint")
                // DEPOIS da primeira passada; sem remapear aqui, a
                // letra cirílica/grega decomposta escapava de todas
                // as comparações e a alça nascia como zona morta.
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
        /// qualquer grafia.
        /// </summary>
        private static void AppendNormalizedChar(StringBuilder sb, char c)
        {
            // Filler invisível de categoria LETRA (Hangul filler
            // U+115F/U+1160/U+3164/U+FFA0, braille em branco
            // U+2800): não é Format nem marca combinante, então
            // entrava no texto plano/só-letras e quebrava o termo
            // ("mi\u3164ra" nascia como zona morta; a loja já
            // descartava). Some, como o zero-width.
            if (c == '\u115F' || c == '\u1160' || c == '\u3164' ||
                c == '\uFFA0' || c == '\u2800')
                return;
            if (c >= '\uFF01' && c <= '\uFF5E')
                c = (char)(c - 0xFEE0);
            UnicodeCategory category =
                CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.Format)
                return;
            // Preenchedor Hangul invisível (ᄟ/ᅠ/ㅤ/ﾠ): letra
            // p/ o Unicode, nada p/ o olho — inserido no termo
            // ("miㅤra") ele quebrava o colado e a alça nascia
            // como zona morta (a loja já descartava).
            if (c == '\u115F' || c == '\u1160' ||
                c == '\u3164' || c == '\uFFA0')
                return;
            // Dígito decimal de outro sistema (١٢٣, १२३, ๑๒๓...):
            // o valor é o mesmo dígito ASCII p/ leet/sufixo
            // ("m١ra" enxergado como "m1ra", como na loja).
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
            // Dígito parentesado/com ponto/duplamente cercado
            // (⑴-⑼, ⒈-⒐, ⓵-⓽, ⓿; idem os de dois dígitos
            // ⑽-⒇/⒑-⒛/⓾): o FormKD do Mono não desfaz e, fora
            // da tabela, o caractere era descartado e o termo
            // quebrava ("m⑴ra"/"mir⓸"/"sigh⓻" nasciam como
            // zona morta; a loja já mapeava 1-9).
            if (c >= '\u2474' && c <= '\u247C')
            {
                sb.Append((char)('1' + (c - '\u2474')));
                return;
            }
            if (c >= '\u2488' && c <= '\u2490')
            {
                sb.Append((char)('1' + (c - '\u2488')));
                return;
            }
            if (c >= '\u24F5' && c <= '\u24FD')
            {
                sb.Append((char)('1' + (c - '\u24F5')));
                return;
            }
            if (c == '\u24FF')
            {
                sb.Append('0');
                return;
            }
            // Dígito sobrescrito/subscrito (¹₁⁰₀⁴₄...): idem
            // cercado — não depender de o FormKD do Mono decompor
            // (a loja já mapeava; "m\u00B9ra"/"s\u2081ght" aqui
            // dependiam do runtime).
            if (c == '\u2070' || c == '\u2080')
            {
                sb.Append('0');
                return;
            }
            if (c == '\u00B9')
            {
                sb.Append('1');
                return;
            }
            if (c == '\u00B2' || c == '\u00B3')
            {
                sb.Append((char)('0' + (c - '\u00B0')));
                return;
            }
            if (c >= '\u2074' && c <= '\u2079')
            {
                sb.Append((char)('4' + (c - '\u2074')));
                return;
            }
            if (c >= '\u2081' && c <= '\u2089')
            {
                sb.Append((char)('1' + (c - '\u2081')));
                return;
            }
            if (c >= '\u247D' && c <= '\u2487')
            {
                sb.Append(10 + (c - '\u247D'));
                return;
            }
            if (c >= '\u2491' && c <= '\u249B')
            {
                sb.Append(10 + (c - '\u2491'));
                return;
            }
            if (c == '\u24FE')
            {
                sb.Append("10");
                return;
            }
            // Letra cercada/parentesada do BMP (ⓜⓘⓡⓐ, ⒨⒤⒭⒜):
            // idem dígito cercado — não depender do FormKD do
            // runtime (a loja já mapeava, as alças não).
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
            // Cherokee minúsculo (ꭰ-ꮿ) é a forma pequena da
            // maiúscula (Ꭰ-Ᏼ): converte p/ a maiúscula e o mapa
            // abaixo decide a latina que ela imita.
            if (c >= '\uAB70' && c <= '\uABBF')
                c = (char)(c - 0xAB70 + 0x13A0);
            switch (c)
            {
                case '\u0430': case '\u0410':
                case '\u03B1': case '\u0391':
                case '\u0251': case '\u0252': case '\u0250':
                case '\u1D00': case '\u1D2C': case '\u1D43':
                case '\u2090': case '\u13AA':
                case '\u2C6D': case '\u2C6F': case '\u2C70':
                case '\u2C80': case '\u2C81':
                case '\u0561': case '\u0531': case '\u00AA':
                    sb.Append('a'); break;
                case '\u00E6': case '\u00C6': case '\u1D01':
                    sb.Append("ae"); break;
                case '\u0432': case '\u0412':
                case '\u03B2': case '\u0392':
                case '\u0299': case '\u1D03': case '\u1D47':
                case '\u13CF':
                    sb.Append('b'); break;
                case '\u1D04': case '\u1D9C': case '\u13DF':
                case '\u216D': case '\u217D':
                case '\u2CA4': case '\u2CA5':
                case '\u0186': case '\u0188':
                case '\u2183': case '\u2184': case '\uA4DA':
                case '\u0187':
                    sb.Append('c'); break;
                // с/ς/ϲ ambíguos (c/s): sentinela p/ a varredura
                // alias decidir pela posição, como μ/υ.
                case '\u0441': case '\u0421':
                case '\u03F2': case '\u03F9': case '\u03C2':
                case '\u03FA': case '\u03FB':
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
                case '\u0565': case '\u0567': case '\u13AC':
                case '\u0535': case '\u0537':
                case '\u2C88': case '\u2C89': case '\u2C7B':
                case '\u0190': case '\u029A':
                    sb.Append('e'); break;
                case '\u0192': case '\uA730': case '\u1D4A':
                    sb.Append('f'); break;
                case '\u0261': case '\u0262': case '\u0581':
                case '\u0193': case '\u0260': case '\uA4D6':
                case '\u1D33': case '\u1D4D': case '\u13A6':
                    sb.Append('g'); break;
                // г (r/g) e γ (r/y) ambíguos: sentinelas.
                case '\u0433': case '\u0413':
                    sb.Append('\u0433'); break;
                case '\u03B3': case '\u0393':
                    sb.Append('\u03B3'); break;
                // ɣ/Ɣ/ˠ (r/g) e η/Η (h/n) ambíguos: sentinelas
                // p/ o alias decidir pela posição ("ɣunsight"
                // com ɣ=g e "sigηt" com η=h escapavam com a
                // leitura única r/n).
                case '\u0263': case '\u0194': case '\u02E0':
                    sb.Append('\u0263'); break;
                case '\u03B7': case '\u0397':
                    sb.Append('\u03B7'); break;
                // Romano composto (Ⅱ/Ⅲ/Ⅳ/Ⅵ/Ⅶ/Ⅷ/Ⅸ/Ⅺ/Ⅻ): vira
                // as letras dele, sem depender de o FormKD do
                // runtime decompor (descartado, ele quebrava o
                // termo em volta).
                case '\u2161': case '\u2171':
                    sb.Append("ii"); break;
                case '\u2162': case '\u2172':
                    sb.Append("iii"); break;
                case '\u2163': case '\u2173':
                    sb.Append("iv"); break;
                case '\u2165': case '\u2175':
                    sb.Append("vi"); break;
                case '\u2166': case '\u2176':
                    sb.Append("vii"); break;
                case '\u2167': case '\u2177':
                    sb.Append("viii"); break;
                case '\u2168': case '\u2178':
                    sb.Append("ix"); break;
                case '\u216A': case '\u217A':
                    sb.Append("xi"); break;
                case '\u216B': case '\u217B':
                    sb.Append("xii"); break;
                case '\u04BB': case '\u04BA':
                case '\u0570': case '\u0540':
                case '\u029C': case '\u02B0': case '\u2095':
                case '\u13BB':
                case '\u0126': case '\u0127': case '\u0266':
                case '\uA4E6':
                    sb.Append('h'); break;
                // н ambíguo (h/n): sentinela.
                case '\u043D': case '\u041D':
                    sb.Append('\u043D'); break;
                case '\u0131':
                case '\u0456': case '\u0406':
                case '\u0457': case '\u0407':
                case '\u03B9': case '\u0399':
                case '\u0268': case '\u0269': case '\u026A':
                case '\u0196': case '\u0197':
                case '\u1D09': case '\u1D7B': case '\u1D35':
                case '\u2071': case '\u1D62': case '\u2129':
                case '\u056B': case '\u13A5': case '\u053B':
                case '\u2160': case '\u2170':
                case '\u2C92': case '\u2C93':
                case '\u04C0': case '\u04CF': case '\uA4F2':
                    sb.Append('i'); break;
                // и ambíguo (i/n): sentinela.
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
                case '\u2096': case '\u056F': case '\u13E6': case '\u053F':
                case '\u2C94': case '\u2C95':
                    sb.Append('k'); break;
                case '\u0142': case '\u0141':
                case '\u029F': case '\u1D0C': case '\u1D38':
                case '\u02E1': case '\u2097':
                case '\u056C': case '\u13DE': case '\u053C':
                case '\u0285': case '\u2113':
                case '\u2C96': case '\u2C97':
                case '\u216C': case '\u217C':
                case '\u019A': case '\u026D': case '\uA4E1':
                // λ: o "l" de "reticλe" (como na loja).
                case '\u03BB':
                    sb.Append('l'); break;
                // л ambíguo (l/n): sentinela.
                case '\u043B': case '\u041B':
                    sb.Append('\u043B'); break;
                case '\u043C': case '\u041C':
                case '\u039C': case '\u0271':
                case '\u026F': case '\u0270':
                case '\u1D0D': case '\u1D39': case '\u1D50':
                case '\u2098': case '\u13B7':
                case '\u216F': case '\u217F':
                case '\u2C6E':
                case '\u2C98': case '\u2C99': case '\uA4DF':
                    sb.Append('m'); break;
                // մ ambíguo (m/u): sentinela.
                case '\u0574': case '\u0544':
                    sb.Append('\u0574'); break;
                case '\u03C0': case '\u03A0':
                case '\u043F': case '\u041F':
                case '\u0274': case '\u1D0E':
                case '\u1D28': case '\u1D2B': case '\u1D3A':
                case '\u207F': case '\u2099':
                case '\u0576': case '\u13C1': case '\u0546':
                case '\u2C9A': case '\u2C9B':
                case '\u014A': case '\u014B':
                case '\u019D': case '\u019E':
                case '\u0272': case '\u0273': case '\uA4E0':
                    sb.Append('n'); break;
                // ν (v/n) e ո (n/u) ambíguos: sentinelas.
                case '\u03BD': case '\u039D':
                    sb.Append('\u03BD'); break;
                case '\u0578': case '\u0548':
                    sb.Append('\u0578'); break;
                case '\u00F8': case '\u00D8':
                case '\u043E': case '\u041E':
                case '\u03BF': case '\u039F':
                case '\u03B8': case '\u0398':
                case '\u0275': case '\u1D0F': case '\u1D10':
                case '\u1D3C': case '\u1D52': case '\u2092':
                case '\u13A3':
                case '\u0585': case '\u0555':
                case '\u00BA': case '\u0264':
                case '\u2CB0': case '\u2CB1':
                case '\u2C9E': case '\u2C9F':
                case '\u019F': case '\u0254': case '\u2126':
                case '\uA4F3':
                    sb.Append('o'); break;
                // σ (o/s) e ω (w/o) ambíguos: sentinelas.
                case '\u03C3': case '\u03A3':
                    sb.Append('\u03C3'); break;
                case '\u03C9': case '\u03A9':
                    sb.Append('\u03C9'); break;
                case '\u0153': case '\u0152': case '\u0276':
                    sb.Append("oe"); break;
                case '\u1D18': case '\u1D29': case '\u1D7D':
                case '\u1D3E': case '\u1D56': case '\u209A':
                case '\u0584': case '\u057A': case '\u13E2':
                case '\u0553': case '\u0583':
                case '\u054A': case '\u2CA0': case '\u2CA1':
                case '\u2CA2': case '\u2CA3':
                case '\u00FE': case '\u00DE': case '\uA4D1':
                    sb.Append('p'); break;
                // р/ρ ambíguos (p/r): sentinelas.
                case '\u0440': case '\u0420':
                    sb.Append('\u0440'); break;
                case '\u03C1': case '\u03A1': case '\u03F1':
                case '\u03FC':
                    sb.Append('\u03C1'); break;
                case '\u044F': case '\u042F':
                case '\u0279': case '\u0280': case '\u0281':
                case '\u1D19': case '\u1D1A': case '\u1D26':
                case '\u1D3F': case '\u02B3': case '\u1D63':
                case '\u13A1':
                case '\u0580': case '\u054C': case '\u0550':
                case '\u01A6':
                case '\u027C': case '\u027D': case '\u027E':
                    sb.Append('r'); break;
                case '\u0455': case '\u0405':
                case '\u017F': case '\u0282': case '\uA731':
                case '\u01A7': case '\u01A8': case '\u01A9':
                case '\u0283': case '\uA4E2':
                case '\u02E2': case '\u209B': case '\u13CD':
                    sb.Append('s'); break;
                case '\u00DF':
                    sb.Append("ss"); break;
                case '\u0442': case '\u0422':
                case '\u03C4': case '\u03A4':
                case '\u0288': case '\u0287':
                case '\u1D1B': case '\u1D40': case '\u1D57':
                case '\u209C': case '\u13A2': case '\u057F': case '\u054F':
                case '\u2CA6': case '\u2CA7':
                case '\u0166': case '\u0167':
                case '\u01AC': case '\u01AD': case '\u01AE':
                case '\uA4D4':
                    sb.Append('t'); break;
                case '\u0289': case '\u028A': case '\u01B1':
                case '\u1D1C': case '\u1D7E': case '\u1D1D':
                case '\u1D41': case '\u1D58': case '\u1D64':
                case '\u13ED':
                    sb.Append('u'); break;
                // ս ambíguo (u/s): sentinela.
                case '\u057D': case '\u054D':
                    sb.Append('\u057D'); break;
                // μ/υ sentinelas: leitura m/u e u/y decidida no
                // IsCrosshairId (as duas são testadas).
                case '\u03BC': case '\u00B5':
                    sb.Append('\u03BC'); break;
                case '\u03C5': case '\u03A5': case '\u03D2':
                    sb.Append('\u03C5'); break;
                case '\u028B': case '\u028C':
                case '\u1D20': case '\u1D65':
                case '\u057E': case '\u13E4': case '\u054E':
                case '\u0552':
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
                    sb.Append('x'); break;
                // х/χ ambíguos (x/h): sentinelas.
                case '\u0445': case '\u0425':
                    sb.Append('\u0445'); break;
                case '\u03C7': case '\u03A7':
                    sb.Append('\u03C7'); break;
                case '\u028F': case '\u1D7F': case '\u0575':
                case '\u0545':
                case '\u02B8': case '\u13EF':
                case '\u2CA8': case '\u2CA9':
                    sb.Append('y'); break;
                // у ambíguo (u/y): sentinela.
                case '\u0443': case '\u0423':
                    sb.Append('\u0443'); break;
                case '\u03B6': case '\u0396': case '\u1D22':
                case '\u0292': case '\u1DBB': case '\u13C3':
                    sb.Append('z'); break;
                // Símbolo-letra vira símbolo leet equivalente
                // ANTES do FormKD, que o desfaria p/ letra(s)
                // (℡->TEL, ℼ->n, ₨->Rs, °->o, ×->x, ℮->e, ℹ->i)
                // e perderia a leitura de separador
                // ("cross×hair"/"cross°hair" inseridos, "si-×ght"
                // partido). Como símbolo/dígito leet ele vale a
                // letra no alias e some no só-letras. ×/ℼ não têm
                // símbolo leet ASCII: sentinela de uso privado
                // (\uE000=x, \uE001=p/o), que o FormKD não toca.
                case '\u00B0': sb.Append('0'); break;
                case '\u00D7': case '\u2715': case '\u2716':
                case '\u2573': case '\u2717': case '\u2718':
                    sb.Append('\uE000'); break;
                case '\u212E': sb.Append('3'); break;
                case '\u2139': sb.Append('|'); break;
                case '\u211B': case '\u211C': case '\u211D':
                case '\u20A8':
                    sb.Append('\u00AE'); break;
                case '\u2121': sb.Append('+'); break;
                case '\u213C': sb.Append('\uE001'); break;
                // φ/Φ/ф/Ф ambíguos (o/p): sentinela p/ o alias.
                case '\u03C6': case '\u03A6':
                case '\u0444': case '\u0424':
                    sb.Append('\u03C6'); break;
                // Símbolo vertical disfarçado de i/l ("m¡ra"/
                // "m│ra", como no controller): vira o '|' leet,
                // que o alias lê como i E l e a leitura partida
                // do "sight" pode pular como separador. Sem
                // mapear ele era descartado e o termo quebrava.
                case '\u00A1': case '\u00A6': case '\u2502':
                case '\u01C0': case '\u01C1': case '\u2223':
                case '\u2758':
                    sb.Append('|'); break;
                // Alinhamento com a loja (HudLayoutStore), que já
                // barrava e as alças não: letra estendida/medieval/
                // combinante (0363-036F some como marca se não mapear
                // na 1ª passada), letterlike (ℂℋℳℴ), símbolo com
                // desenho de letra (∀∃∩∪⊂⊤∑), grego/cirílico que
                // faltava (ΞΨЗЧ, ϽϾϿ, ՑՖռ) e IPA/small-cap restante
                // — "mi\u057Ca"/"\u0551rosshair"/"cross\u2C8Eair"/
                // "gun\u212Fsight" nasciam como zona morta. Λ é
                // ambíguo (a de "mirΛ", l de "reticΛe"): sentinela
                // \uE002 p/ o alias decidir, como ×/ℼ. ℯ vira o
                // símbolo leet '3' (=e), não a letra, p/ também
                // valer separador inserido ("gunℯsight").
                case '\u2070': case '\u2080':
                    sb.Append('0'); break;
                case '\u00B9':
                    sb.Append('1'); break;
                case '\u0417': case '\u0437': case '\u212F':
                    sb.Append('3'); break;
                case '\u0427': case '\u0447':
                    sb.Append('4'); break;
                case '\u02C6': case '\u2227':
                    sb.Append('^'); break;
                case '\u023A': case '\u0363': case '\u1D8F': case '\u1DF2':
                case '\u212B': case '\u2200': case '\u2C65': case '\uAB31':
                    sb.Append('a'); break;
                case '\u042C': case '\u044C': case '\u1D2E': case '\u1D5D':
                case '\u1D66': case '\u212C':
                    sb.Append('b'); break;
                case '\u023B': case '\u023C': case '\u0255': case '\u0368':
                case '\u03F6': case '\u03FD': case '\u03FE': case '\u03FF':
                case '\u0551': case '\u1DD7': case '\u2102': case '\u212D':
                case '\u2282': case '\uA792': case '\uA793': case '\uA794':
                case '\uA7C4': case '\uA7F2':
                    sb.Append('c'); break;
                case '\u018A': case '\u018B': case '\u018C': case '\u0221':
                case '\u0256': case '\u0257': case '\u0369': case '\u1D5F':
                case '\u1D6D': case '\u1D81': case '\u1D91': case '\u20AF':
                case '\u2145': case '\u2146': case '\u2202': case '\uA7C7':
                case '\uA7C8':
                    sb.Append('d'); break;
                case '\u0246': case '\u0247': case '\u0364': case '\u039E':
                case '\u03BE': case '\u1D92': case '\u2107': case '\u2130':
                case '\u2147': case '\u2203': case '\u2208': case '\u2C78':
                case '\uAB32': case '\uAB34':
                    sb.Append('e'); break;
                case '\u0556': case '\u0586': case '\u1DA0': case '\u2131':
                case '\u214E': case '\uA7F3':
                    sb.Append('f'); break;
                case '\u01E4': case '\u01E5': case '\u029B': case '\u1D83':
                case '\u1DDA': case '\u1DDB': case '\u210A': case '\u2141':
                case '\uA7A0': case '\uA7A1':
                    sb.Append('g'); break;
                case '\u036A': case '\u1D34': case '\u20B4': case '\u210B':
                case '\u210C': case '\u210D': case '\u210E': case '\u2C67':
                case '\u2C68': case '\u2C8E': case '\u2C8F': case '\uA795':
                case '\uA7AA':
                    sb.Append('h'); break;
                case '\u0365': case '\u1D96': case '\u2110': case '\u2111':
                case '\u2148': case '\uA7AE': case '\uA7FE':
                    sb.Append('i'); break;
                case '\u2149':
                    sb.Append('j'); break;
                case '\u0198': case '\u0199': case '\u1D84': case '\u1DDC':
                case '\u212A': case '\u2C69': case '\u2C6A': case '\uA740':
                case '\uA741': case '\uA742': case '\uA743': case '\uA744':
                case '\uA745': case '\uA7A2': case '\uA7A3':
                    sb.Append('k'); break;
                case '\u0234': case '\u023D': case '\u026B': case '\u026C':
                case '\u1D85': case '\u1DDD': case '\u1DDE': case '\u1DEC':
                case '\u20B6': case '\u2112': case '\u2142': case '\u2143':
                case '\u2C60': case '\u2C61': case '\u2C62': case '\uA748':
                case '\uA749': case '\uA78E': case '\uA7AD': case '\uAB37':
                case '\uAB38': case '\uAB39':
                    sb.Append('l'); break;
                case '\u036B': case '\u1D6F': case '\u1D86': case '\u1DDF':
                case '\u2133': case '\uAB3A':
                    sb.Append('m'); break;
                case '\u0149': case '\u0220': case '\u0235': case '\u1D70':
                case '\u1D87': case '\u1DE0': case '\u1DE1': case '\u2115':
                case '\u220F': case '\u2229': case '\uA790': case '\uA791':
                case '\uA7A4': case '\uA7A5': case '\uAB3B':
                    sb.Append('n'); break;
                case '\u0366': case '\u03F4': case '\u1DED': case '\u1DF3':
                case '\u2134': case '\u2C7A': case '\uA74A': case '\uA74B':
                case '\uA74C': case '\uA74D': case '\uAB3D': case '\uAB3E':
                    sb.Append('o'); break;
                case '\u01A4': case '\u01A5': case '\u1D71': case '\u1D88':
                case '\u1DEE': case '\u2118': case '\u2119': case '\u2C63':
                case '\uA750': case '\uA751': case '\uA752': case '\uA753':
                case '\uA754': case '\uA755':
                    sb.Append('p'); break;
                case '\u024A': case '\u024B': case '\u02A0': case '\u03D8':
                case '\u03D9': case '\u211A': case '\u213A': case '\uA756':
                case '\uA757': case '\uA758': case '\uA759': case '\uA7AF':
                case '\uA7F4':
                    sb.Append('q'); break;
                case '\u024C': case '\u024D': case '\u036C': case '\u057C':
                case '\u1D72': case '\u1D73': case '\u1D89': case '\u1DCA':
                case '\u1DE2': case '\u1DE3': case '\u211E': case '\u211F':
                case '\u2C64': case '\uA75A': case '\uA75B': case '\uA7A6':
                case '\uA7A7': case '\uAB46': case '\uAB47': case '\uAB49':
                    sb.Append('r'); break;
                case '\u023F': case '\u1D74': case '\u1D8A': case '\u1DE4':
                case '\u2C7E': case '\uA7A8': case '\uA7A9': case '\uA7C5':
                case '\uA7C9': case '\uA7CA':
                    sb.Append('s'); break;
                case '\u01AB': case '\u0236': case '\u023E': case '\u036D':
                case '\u1D75': case '\u22A4': case '\u22A5': case '\u2C66':
                    sb.Append('t'); break;
                case '\u0244': case '\u0367': case '\u1D99': case '\u1DF0':
                case '\u1DF4': case '\u222A': case '\uA7B8': case '\uA7B9':
                case '\uAB4E': case '\uAB4F': case '\uAB52':
                    sb.Append('u'); break;
                case '\u01B2': case '\u036E': case '\u1D5B': case '\u1D8C':
                case '\u2123': case '\u2228': case '\u2C71': case '\u2C74':
                case '\u2C7D': case '\uA75E': case '\uA75F':
                    sb.Append('v'); break;
                case '\u01B3': case '\u01B4': case '\u024E': case '\u024F':
                case '\u03A8': case '\u03C8': case '\u1EFE': case '\u1EFF':
                case '\u2144': case '\uAB5A':
                    sb.Append('y'); break;
                case '\u0536': case '\u2124': case '\u2128':
                    sb.Append('z'); break;
                case '\u02DC':
                    sb.Append('~'); break;
                case '\u1D5E': case '\u1D67':
                    sb.Append('\u0263'); break;
                case '\u2211':
                    sb.Append('\u03C3'); break;
                case '\u1D60': case '\u1D69':
                    sb.Append('\u03C6'); break;
                case '\u1D68':
                    sb.Append('\u0440'); break;
                case '\u1D61': case '\u1D6A':
                    sb.Append('\u0445'); break;
                case '\u039B':
                    sb.Append('\uE002'); break;
                default: sb.Append(c); break;
            }
        }

        /// <summary>
        /// Letra/dígito suplementar como ASCII, ou '\0' se não for
        /// um deles: matemático (U+1D400–U+1D6A3, estilos de 52 em
        /// 52: A-Z depois a-z; U+1D7CE–U+1D7FF, dígitos de 10 em
        /// 10) e letra cercada/quadrada/regional (U+1F130–U+1F149
        /// quadrada, U+1F150–U+1F169 cercada negativa, U+1F170–
        /// U+1F189 quadrada negativa, U+1F1E6–U+1F1FF regional —
        /// blocos de 26, A-Z). O FormKD do Mono não desfaz nenhum
        /// deles e, sem mapa, o par de surrogates era pulado como
        /// separador: "🇲ira" não colava p/ "mira". Buracos
        /// reservados dos blocos matemáticos (letra que já existia
        /// noutro ponto, ex. ℭ) mapeiam p/ a letra do buraco —
        /// inofensivo: id legítimo não usa o plano suplementar.
        /// </summary>
        private static char SupplementaryAlphanumeric(int codePoint)
        {
            if (codePoint >= 0x1D400 && codePoint <= 0x1D6A3)
            {
                int idx = (codePoint - 0x1D400) % 52;
                return (char)(idx < 26 ? 'A' + idx : 'a' + idx - 26);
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

        /// <summary>
        /// Recusa tardia da alça da mira: o OnEnable só enxerga o
        /// ElementId se ele já estiver posto na ativação. Se um dia o id
        /// for atribuído/trocado com a alça já ativa, o primeiro toque
        /// desliga raycasts e componente em vez de deixar uma zona morta
        /// capturando toque sobre o centro da tela (o gesto seguinte
        /// atravessa até o fundo bloqueador, nunca ao gameplay).
        /// Devolve true se a alça foi desativada por ser da mira.
        /// </summary>
        internal static bool DisableIfCrosshair(MonoBehaviour handle,
            string elementId)
        {
            if (!IsCrosshairId(elementId)) return false;
            DisableRaycasts(handle);
            handle.enabled = false;
            return true;
        }

        /// <summary>
        /// Alça da mira construída por engano: desliga o raycast de todos
        /// os gráficos dela (inclusive a área invisível do grip) para o
        /// toque atravessar até o fundo bloqueador da personalização —
        /// nunca capturar o toque nem vazá-lo para o gameplay atrás.
        /// </summary>
        internal static void DisableRaycasts(MonoBehaviour handle)
        {
            // Graphic, não só Image: qualquer gráfico filho (texto do
            // rótulo incluído) que um dia nasça com raycast ligado não
            // pode capturar o toque da alça inerte.
            Graphic[] graphics =
                handle.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
                graphics[i].raycastTarget = false;
        }

        /// <summary>
        /// Só o botão esquerdo/toque comanda a alça: clique direito ou do
        /// meio (editor/desktop) não seleciona nem arrasta elemento.
        /// </summary>
        internal static bool IsPrimaryPointer(PointerEventData eventData)
        {
            return eventData != null &&
                   eventData.button == PointerEventData.InputButton.Left;
        }
    }

    /// <summary>
    /// Alça de arrastar sobre um elemento do HUD na tela de personalização.
    /// Reivindica o gesto inteiro (down/drag) para o toque não vazar para a
    /// área de câmera nem para o controle real embaixo — arrastar aqui move o
    /// elemento, não atira/pula/anda.
    ///
    /// Precisão: o deslocamento é medido pela posição absoluta do dedo
    /// desde o PointerDown (não pelo delta por frame do EventSystem).
    /// Assim os pixels percorridos até cruzar o limiar de arrasto não se
    /// perdem — o elemento acompanha o dedo 1:1 desde o primeiro
    /// movimento, sem atraso do limiar e sem salto ao começar — e frames
    /// coalescidos/perdidos não comem nem duplicam deslocamento. Sem
    /// arredondamento: o delta fracionário vai inteiro ao controller.
    /// </summary>
    internal sealed class HudDragHandle : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerClickHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal HudCustomizeController Controller;
        internal string ElementId;

        private Vector2 m_LastPosition;
        private bool m_HasLastPosition;
        // Id dono do gesto em curso: se o ElementId for trocado com o
        // dedo na tela (reuso da alça), o arrasto não passa a mover o
        // elemento novo no meio do gesto — só o próximo toque o move.
        private string m_ClaimedElementId;

        internal bool Usable =>
            Controller != null && !string.IsNullOrEmpty(ElementId) &&
            !HudHandlePointerClaim.IsCrosshairId(ElementId);

        private void OnEnable()
        {
            // Mira sem alça: se construída por engano, nasce inerte e sem
            // capturar toque (o ElementId já está posto quando a alça é
            // ativada pelo SyncHandles; na construção ela é desativada
            // logo em seguida e reativada já com o id).
            HudHandlePointerClaim.DisableIfCrosshair(this, ElementId);
        }

        private void OnDisable()
        {
            // Dono interrompido fica gasto: reabrir com o dedo ainda
            // na tela não ressuscita o arrasto (ver ReleaseSpent).
            HudHandlePointerClaim.ReleaseSpent(this);
            m_HasLastPosition = false;
            m_ClaimedElementId = null;
        }

        // Segundo plano/perda de foco com o editor ABERTO: o sistema
        // cancela o toque e o PointerUp pode nunca chegar (o
        // controller já encerra o resize no pause pelo mesmo
        // motivo), mas ninguém desativava a alça — a reivindicação
        // virava dono fantasma e, ao voltar, todo toque novo em
        // qualquer alça/seekbar era rejeitado/gasto até fechar e
        // reabrir o editor. Mesmo gasto do OnDisable, sem desativar:
        // dedo ainda na tela ao voltar não ressuscita o arrasto.
        private void OnApplicationPause(bool paused)
        {
            if (paused) ReleaseGestureOnBackground();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ReleaseGestureOnBackground();
        }

        private void ReleaseGestureOnBackground()
        {
            HudHandlePointerClaim.ReleaseSpent(this);
            m_HasLastPosition = false;
            m_ClaimedElementId = null;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            // Id posto/trocado depois do OnEnable: recusa tardia.
            if (HudHandlePointerClaim.DisableIfCrosshair(this, ElementId))
                return;
            if (!Usable ||
                !HudHandlePointerClaim.IsPrimaryPointer(eventData))
                return;
            // Toque fresco: limpa um eventual registro gasto deste
            // pointerId antes de disputar a reivindicação.
            HudHandlePointerClaim.ClearRejected(eventData.pointerId);
            if (!HudHandlePointerClaim.TryClaim(this, eventData.pointerId))
            {
                // Outro dedo já comanda: este fica gasto até soltar e
                // tocar de novo — nunca herda o gesto (ver o registro
                // de rejeitados na reivindicação).
                HudHandlePointerClaim.MarkRejected(eventData.pointerId);
                return;
            }
            m_LastPosition = eventData.position;
            m_HasLastPosition = true;
            m_ClaimedElementId = ElementId;
            Controller.SelectElement(ElementId);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (HudHandlePointerClaim.DisableIfCrosshair(this, ElementId))
                return;
            if (!Usable ||
                !HudHandlePointerClaim.IsPrimaryPointer(eventData) ||
                HudHandlePointerClaim.WasRejected(eventData.pointerId))
                return;
            if (!HudHandlePointerClaim.IsClaimedBy(this, eventData.pointerId))
            {
                // Arrastou sem o PointerDown ter passado por aqui (alça
                // ativada com o dedo já na tela): só assume se nenhum
                // outro dedo comanda uma alça, e ancora na posição do
                // toque original para o limiar não virar salto.
                if (!HudHandlePointerClaim.TryClaim(this, eventData.pointerId))
                {
                    HudHandlePointerClaim.MarkRejected(eventData.pointerId);
                    return;
                }
                m_LastPosition = eventData.pressPosition;
                m_HasLastPosition = true;
                m_ClaimedElementId = ElementId;
                Controller.SelectElement(ElementId);
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            // Id trocado p/ mira no meio do arrasto: desliga na hora
            // (OnDisable solta a reivindicação), sem zona morta até o
            // dedo levantar.
            if (HudHandlePointerClaim.DisableIfCrosshair(this, ElementId))
                return;
            if (!Usable || !m_HasLastPosition ||
                !HudHandlePointerClaim.IsPrimaryPointer(eventData) ||
                !HudHandlePointerClaim.IsClaimedBy(this, eventData.pointerId))
                return;
            Vector2 delta = eventData.position - m_LastPosition;
            // Atualiza sempre, mesmo com o elemento clampado na borda:
            // o excesso não fica "guardado" para empurrar o elemento
            // quando o dedo voltar — ele responde na hora à reversão.
            m_LastPosition = eventData.position;
            // Âncora acompanha o dedo mesmo com id trocado, mas o
            // delta só move o elemento dono do gesto.
            if (delta != Vector2.zero &&
                ElementId == m_ClaimedElementId)
                Controller.DragElementByScreenDelta(ElementId, delta);
        }

        public void OnEndDrag(PointerEventData eventData) =>
            EndGesture(eventData);

        public void OnPointerUp(PointerEventData eventData)
        {
            // Toque sem arrasto (só selecionar) também solta o dedo.
            EndGesture(eventData);
        }

        private void EndGesture(PointerEventData eventData)
        {
            // Só o dedo dono encerra o gesto. Antes qualquer dedo que
            // soltasse sobre esta alça apagava a âncora: um segundo dedo
            // pousando e soltando na mesma alça no meio do arrasto do
            // primeiro matava o arrasto dele (OnDrag passava a retornar
            // sem âncora até o próximo toque). O botão também conta:
            // no mouse o pointerId é o mesmo (-1) p/ todos os botões,
            // então soltar o botão direito no meio do arrasto com o
            // esquerdo não pode encerrar o gesto do esquerdo.
            if (!HudHandlePointerClaim.IsPrimaryPointer(eventData))
                return;
            if (HudHandlePointerClaim.IsClaimedBy(this, eventData.pointerId))
            {
                HudHandlePointerClaim.Release(this, eventData.pointerId);
                m_HasLastPosition = false;
                m_ClaimedElementId = null;
            }
            HudHandlePointerClaim.ClearRejected(eventData.pointerId);
        }

        // Reivindica o clique para ele não borbulhar para fora da alça.
        public void OnPointerClick(PointerEventData eventData) { }
    }

    /// <summary>
    /// Alça de canto (inferior direito do elemento selecionado) para
    /// redimensionar arrastando para fora/dentro. Fica por cima da alça de
    /// arrastar, então o gesto nela muda o tamanho, não a posição.
    ///
    /// Precisão: a base do resize (escala + distância do dedo ao centro)
    /// é fixada UMA vez, no PointerDown, na posição exata do toque.
    /// Antes o BeginDrag chamava BeginResize de novo e reancorava a base
    /// já depois do limiar de arrasto: o trecho inicial do gesto era
    /// descartado e o elemento só começava a responder atrasado.
    /// </summary>
    internal sealed class HudResizeGrip : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerClickHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal HudCustomizeController Controller;
        internal string ElementId;

        // Id dono do resize em curso (ver HudDragHandle): trocar o
        // ElementId com o dedo na tela não transfere o gesto — a base
        // do BeginResize é do elemento original.
        private string m_ClaimedElementId;

        internal bool Usable =>
            Controller != null && !string.IsNullOrEmpty(ElementId) &&
            !HudHandlePointerClaim.IsCrosshairId(ElementId);

        private void OnEnable()
        {
            HudHandlePointerClaim.DisableIfCrosshair(this, ElementId);
        }

        private void OnDisable()
        {
            // Dono interrompido fica gasto: reabrir com o dedo ainda
            // na tela não ressuscita o resize (ver ReleaseSpent).
            HudHandlePointerClaim.ReleaseSpent(this);
            m_ClaimedElementId = null;
        }

        // Segundo plano/perda de foco com o editor aberto: idem
        // HudDragHandle — o controller zera o resize no pause, mas
        // a reivindicação do grip ficava dona fantasma bloqueando
        // alças/seekbars ao voltar. Gasto até retocar, sem desativar.
        private void OnApplicationPause(bool paused)
        {
            if (paused) ReleaseGestureOnBackground();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ReleaseGestureOnBackground();
        }

        private void ReleaseGestureOnBackground()
        {
            HudHandlePointerClaim.ReleaseSpent(this);
            m_ClaimedElementId = null;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            // Id posto/trocado depois do OnEnable: recusa tardia.
            if (HudHandlePointerClaim.DisableIfCrosshair(this, ElementId))
                return;
            if (!Usable ||
                !HudHandlePointerClaim.IsPrimaryPointer(eventData))
                return;
            HudHandlePointerClaim.ClearRejected(eventData.pointerId);
            if (!HudHandlePointerClaim.TryClaim(this, eventData.pointerId))
            {
                // Dedo gasto até soltar: não herda o resize quando o
                // dedo dono soltar (ver registro de rejeitados).
                HudHandlePointerClaim.MarkRejected(eventData.pointerId);
                return;
            }
            m_ClaimedElementId = ElementId;
            Controller.BeginResize(ElementId, eventData);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (HudHandlePointerClaim.DisableIfCrosshair(this, ElementId))
                return;
            if (!Usable ||
                !HudHandlePointerClaim.IsPrimaryPointer(eventData) ||
                HudHandlePointerClaim.WasRejected(eventData.pointerId) ||
                HudHandlePointerClaim.IsClaimedBy(this, eventData.pointerId))
                return;
            // Sem PointerDown por aqui (alça ativada com o dedo já na
            // tela): ancora a base na posição do toque original, não na
            // posição já além do limiar, para não perder o trecho inicial.
            if (!HudHandlePointerClaim.TryClaim(this, eventData.pointerId))
            {
                HudHandlePointerClaim.MarkRejected(eventData.pointerId);
                return;
            }
            var press = new PointerEventData(EventSystem.current)
            {
                pointerId = eventData.pointerId,
                position = eventData.pressPosition,
                pressPosition = eventData.pressPosition,
                button = eventData.button,
                // pressEventCamera é derivado disto (somente leitura):
                // sem copiar, PointerInRoot converteria com câmera nula.
                pointerPressRaycast = eventData.pointerPressRaycast,
            };
            m_ClaimedElementId = ElementId;
            Controller.BeginResize(ElementId, press);
        }

        public void OnDrag(PointerEventData eventData)
        {
            // Id trocado p/ mira no meio do resize: desliga na hora
            // (OnDisable solta a reivindicação), sem zona morta.
            if (HudHandlePointerClaim.DisableIfCrosshair(this, ElementId))
                return;
            if (!Usable || ElementId != m_ClaimedElementId ||
                !HudHandlePointerClaim.IsPrimaryPointer(eventData) ||
                !HudHandlePointerClaim.IsClaimedBy(this, eventData.pointerId))
                return;
            Controller.ResizeToPointer(ElementId, eventData);
        }

        public void OnEndDrag(PointerEventData eventData) =>
            EndGesture(eventData);

        public void OnPointerUp(PointerEventData eventData) =>
            EndGesture(eventData);

        private void EndGesture(PointerEventData eventData)
        {
            // Botão direito/do meio soltando (mesmo pointerId do mouse)
            // não encerra o resize do botão esquerdo (ver HudDragHandle).
            if (!HudHandlePointerClaim.IsPrimaryPointer(eventData))
                return;
            if (HudHandlePointerClaim.IsClaimedBy(this, eventData.pointerId))
                m_ClaimedElementId = null;
            HudHandlePointerClaim.Release(this, eventData.pointerId);
            HudHandlePointerClaim.ClearRejected(eventData.pointerId);
        }

        public void OnPointerClick(PointerEventData eventData) { }
    }

    /// <summary>
    /// Acabamento de toque dos seekbars do painel (Tamanho/Opacidade/
    /// Volume): ao pressionar/arrastar, a alça cresce um pouco, um halo
    /// branco suave aparece ao redor dela e o preenchimento clareia — o
    /// estado de toque fica claro sem neon e sem mudar função/faixa. No
    /// estado desabilitado (sem elemento selecionado), trilha e
    /// preenchimento esmaecem junto com a alça. Vive no mesmo objeto do
    /// Slider, então recebe os mesmos gestos que ele.
    ///
    /// Multitoque: só UM dedo comanda o seekbar (Tamanho/Opacidade/
    /// Volume), como nas alças. O Slider uGUI sozinho aceita o segundo
    /// dedo: o PointerDown/Drag dele salta o valor para onde ele
    /// pousou e os dois dedos passam a brigar (opacidade/tamanho
    /// pulando entre as duas posições). Como o feedback vive no mesmo
    /// objeto DEPOIS do Slider (ordem de construção no overlay), ele
    /// recebe cada gesto logo após o Slider e desfaz o salto do dedo
    /// intruso restaurando o valor do dedo dono — o onValueChanged
    /// dispara de volta no mesmo despacho, sem frame intermediário
    /// renderizado com o valor errado. O dedo intruso fica gasto até
    /// soltar e tocar de novo: nunca herda o seekbar quando o dono
    /// solta no meio do arrasto dele. Para isso ele fica registrado
    /// como rejeitado: antes, ao o dono soltar, m_Pressed caía e o
    /// OnDrag do intruso (ainda na tela, alvo de arrasto do Slider
    /// desde o toque dele) retornava sem restaurar — o Slider uGUI
    /// não guarda pointerId, então a opacidade/tamanho passava a
    /// seguir o segundo dedo sem ele nunca ter sido o dono. O mesmo
    /// registro cobre dedo que pousou com o seekbar desabilitado
    /// (sem seleção) e arrasta depois que ele habilita, e arrasto
    /// que chega sem PointerDown por aqui (feedback ativado com o
    /// dedo já na tela): gasto até soltar e tocar de novo.
    ///
    /// Um dono só no gesto inteiro, não só neste seekbar: o dono
    /// reivindica o mesmo HudHandlePointerClaim das alças. Sem isto
    /// dois dedos comandavam dois seekbars ao mesmo tempo
    /// (Tamanho+Opacidade), e pior: com um dedo arrastando a
    /// Opacidade, outro dedo pousando numa alça selecionava outro
    /// elemento, o painel sincronizava o seekbar p/ o valor dele e
    /// o arrasto em curso passava a gravar transparência no
    /// elemento novo. Com a reivindicação, o segundo dedo (noutro
    /// seekbar ou numa alça) é rejeitado/gasto e o salto que o
    /// Slider dele já aplicou é desfeito no mesmo despacho; e com
    /// uma alça arrastando/redimensionando, pousar no seekbar não
    /// salta o valor nem rouba o gesto.
    ///
    /// Âncora nunca velha: restaurar p/ um valor de antes de uma
    /// sincronização legítima (seleção trocada com o painel
    /// minimizado sincroniza a Opacidade ao reabrir) gravaria a
    /// transparência errada no elemento selecionado. O Update
    /// adota o valor vigente, mas o despacho de toque do frame
    /// pode vir antes dele — então o PointerEnter (que o
    /// EventSystem manda antes do PointerDown do mesmo toque, e
    /// antes do Drag de um dedo que entra arrastando) refresca a
    /// âncora com o valor ainda legítimo, o LateUpdate adota de
    /// novo e o willRenderCanvases adota por último, depois de
    /// qualquer LateUpdate: a ordem de LateUpdate entre
    /// controller (que sincroniza no dele) e feedback não é
    /// garantida, e dedo gasto já dentro do seekbar (sem
    /// PointerEnter novo) arrastando no frame seguinte, antes do
    /// Update daqui, restaurava p/ a transparência do elemento
    /// anterior. Sem isto, intruso antes do primeiro Update
    /// restaurava p/ a âncora velha (ou adotava o próprio salto,
    /// se ainda não havia âncora porque o feedback nasceu antes
    /// do Slider). Resta o mesmo despacho: dedo gasto já dentro
    /// do seekbar desabilitado, outro dedo seleciona um elemento
    /// (sincroniza a Opacidade e habilita o seekbar) e o arrasto
    /// do gasto é despachado logo em seguida, antes de qualquer
    /// Update/LateUpdate/willRender adotar o valor sincronizado
    /// — restaurar p/ a âncora velha gravava a transparência do
    /// elemento anterior no recém-selecionado. O onValueChanged
    /// registra a sequência: sincronização durante o gesto de
    /// outro dono seguida do salto do intruso faz a âncora
    /// nascer no valor sincronizado, não no velho nem no salto.
    ///
    /// Scroll/setas também têm um dono só: o Slider uGUI aceita
    /// roda do mouse (IScrollHandler) e setas com ele selecionado
    /// (IMoveHandler) sem passar pelo PointerDown — com um dedo
    /// arrastando este seekbar, uma alça ou outro seekbar, a roda
    /// sobre a Opacidade mudava a transparência por fora da
    /// reivindicação. Sem gesto em curso, scroll/seta é o dono
    /// momentâneo e o valor dele vira a âncora.
    /// </summary>
    internal sealed class HudSliderFeedback : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerClickHandler,
        IPointerEnterHandler, IDragHandler, IEndDragHandler,
        IScrollHandler, IMoveHandler
    {
        internal Slider Slider;
        internal RectTransform Knob;
        internal Image Halo;
        internal Image Fill;
        internal Image Track;

        private bool m_Pressed;
        private int m_PointerId;
        // Dedos gastos neste seekbar (pousaram com outro dono, com o
        // seekbar desabilitado, ou arrastaram sem PointerDown por
        // aqui): o arrasto deles é desfeito mesmo depois que o dono
        // solta, até eles soltarem e tocarem de novo. Sobrevive ao
        // OnDisable de propósito (painel minimizado/reaberto com o
        // dedo ainda na tela não ressuscita o gesto); um PointerDown
        // novo com o mesmo pointerId limpa o registro — toque fresco
        // por definição, mesmo se o PointerUp anterior se perdeu.
        private readonly HashSet<int> m_RejectedPointers =
            new HashSet<int>();
        // Valor comandado pelo dedo dono: âncora contra o salto do
        // segundo dedo. Acompanha o arrasto do dono e qualquer
        // sincronização legítima (Update adota o valor vigente),
        // então restaurar nunca volta para um valor velho.
        private float m_OwnerValue;
        // Âncora só vale depois de lida de um Slider real (OnEnable
        // com Slider posto, Update, toque dono/morto): o feedback é
        // construído antes de o overlay atribuir o Slider, então um
        // gesto intruso antes do primeiro Update restauraria p/ o
        // 0 inicial (opacidade/tamanho no mínimo) em vez de desfazer
        // o salto. Sem âncora, adota o valor vigente — nunca inventa.
        private bool m_HasOwnerValue;
        // Sequência de onValueChanged desde a última adoção da
        // âncora: a penúltima e a última mudança, quantas foram, a
        // geração da reivindicação e quem era o dono na primeira.
        // Sincronização legítima durante o gesto de outro dono
        // (seleção trocada numa alça sincroniza a Opacidade)
        // seguida do salto do dedo gasto no MESMO despacho aparece
        // como 2+ mudanças com geração nova e dono alheio — a
        // âncora nasce na penúltima (a última sincronizada; a
        // última é o salto). Penúltima, não primeira: duas
        // sincronizações legítimas no mesmo lote de eventos
        // (selecionar A, selecionar B/redimensionar sincronizando
        // o Tamanho de novo) antes do salto faziam a âncora nascer
        // no valor de A e o restaurar gravava a opacidade/tamanho
        // de A no elemento B. Salto sozinho é 1 mudança; salto com
        // ressincronização de volta pelo painel é 2+ sem geração
        // nova/dono alheio na primeira. Ver o resumo.
        private Slider m_SubscribedSlider;
        private float m_PendingPreviousValue;
        private float m_PendingLastValue;
        private int m_PendingCount;
        private int m_PendingGeneration;
        private MonoBehaviour m_PendingClaimOwner;
        private int m_BaselineGeneration;
        private bool m_RestoringValue;
        private float m_PressAmount;
        private float m_Dim = 1f;

        // Enter vem antes do down/drag do mesmo dedo e o Slider
        // ainda não saltou: o valor vigente é o legítimo. Refresca
        // a âncora p/ o desfazer do intruso nunca voltar a um valor
        // de antes de uma sincronização (nem adotar o salto por
        // falta de âncora). Com dono na tela não refresca: a âncora
        // é o valor que o dono está comandando.
        public void OnPointerEnter(PointerEventData eventData)
        {
            EnsureSubscription();
            if (Slider == null || m_Pressed ||
                !HudHandlePointerClaim.IsPrimaryPointer(eventData))
                return;
            AdoptOwnerValue();
        }

        // Valor vigente vira a âncora (sincronização legítima nunca
        // é desfeita como salto de intruso). Só lê: seguro também
        // no willRenderCanvases, que roda antes da renderização.
        private void AdoptOwnerValue()
        {
            if (Slider == null) return;
            m_OwnerValue = Slider.value;
            m_HasOwnerValue = true;
            ClearPending();
        }

        private void ClearPending()
        {
            m_PendingCount = 0;
            m_PendingClaimOwner = null;
            m_BaselineGeneration = HudHandlePointerClaim.Generation;
        }

        // Assina o onValueChanged do Slider vigente (o campo é
        // posto pelo overlay depois da construção e pode trocar
        // num reparo do painel): sem isto a sincronização no
        // mesmo despacho do salto do intruso era invisível.
        private void EnsureSubscription()
        {
            if (ReferenceEquals(m_SubscribedSlider, Slider)) return;
            if (m_SubscribedSlider != null)
                m_SubscribedSlider.onValueChanged
                    .RemoveListener(OnSliderValueChanged);
            m_SubscribedSlider = Slider;
            if (m_SubscribedSlider != null)
                m_SubscribedSlider.onValueChanged
                    .AddListener(OnSliderValueChanged);
            ClearPending();
        }

        private void OnSliderValueChanged(float value)
        {
            if (m_RestoringValue) return;
            if (m_PendingCount == 0)
            {
                m_PendingGeneration =
                    HudHandlePointerClaim.Generation;
                m_PendingClaimOwner =
                    HudHandlePointerClaim.ClaimOwner;
            }
            else
                m_PendingPreviousValue = m_PendingLastValue;
            m_PendingLastValue = value;
            m_PendingCount++;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            // Só o dedo que pressionou comanda o seekbar: um segundo
            // dedo pousando/soltando nele não liga nem desliga o estado
            // de toque do primeiro — e o salto de valor que o Slider já
            // aplicou para a posição dele é desfeito na hora. Clique
            // direito/do meio (editor/desktop) também não acende o
            // estado de toque — o Slider já o ignora, o feedback
            // acompanha.
            EnsureSubscription();
            if (Slider == null ||
                !HudHandlePointerClaim.IsPrimaryPointer(eventData))
                return;
            // Toque fresco prova que o toque anterior deste
            // pointerId acabou: limpa um registro gasto das alças
            // cujo PointerUp se perdeu (alça desativada no meio),
            // senão um BeginDrag legítimo futuro fica bloqueado.
            HudHandlePointerClaim.ClearRejected(eventData.pointerId);
            if (m_Pressed)
            {
                if (eventData.pointerId != m_PointerId)
                {
                    // Intruso gasto até soltar: registrado p/ o
                    // arrasto dele continuar desfeito mesmo depois
                    // que o dono soltar (herança do seekbar).
                    m_RejectedPointers.Add(eventData.pointerId);
                    RestoreOwnerValue();
                }
                return;
            }
            // Toque fresco: limpa um eventual registro gasto deste
            // pointerId antes de disputar a posse.
            m_RejectedPointers.Remove(eventData.pointerId);
            if (!Slider.interactable)
            {
                // Pousou num seekbar morto (sem seleção): se ele
                // habilitar com o dedo ainda na tela (outro dedo
                // selecionou um elemento), o arrasto deste dedo não
                // salta a opacidade/tamanho — gasto até retocar. O
                // Slider ignorou este toque, então o valor vigente é
                // a âncora legítima.
                m_RejectedPointers.Add(eventData.pointerId);
                AdoptOwnerValue();
                return;
            }
            if (!HudHandlePointerClaim.TryClaim(this, eventData.pointerId))
            {
                // Outro gesto já comanda (alça arrastando/
                // redimensionando ou outro seekbar): este dedo fica
                // gasto e o salto que o Slider já aplicou p/ a
                // posição dele é desfeito já — a âncora NÃO nasce
                // aqui, ela é o valor de antes do salto.
                m_RejectedPointers.Add(eventData.pointerId);
                RestoreOwnerValue();
                return;
            }
            m_Pressed = true;
            m_PointerId = eventData.pointerId;
            // O Slider já aplicou o valor deste toque (mesmo objeto,
            // construído antes): a âncora nasce no valor tocado.
            AdoptOwnerValue();
        }

        public void OnDrag(PointerEventData eventData)
        {
            EnsureSubscription();
            if (Slider == null ||
                !HudHandlePointerClaim.IsPrimaryPointer(eventData))
                return;
            if (m_Pressed && eventData.pointerId == m_PointerId)
            {
                AdoptOwnerValue();
                return;
            }
            // Intruso (com ou sem dono ainda na tela), dedo gasto ou
            // arrasto sem PointerDown por aqui: o Slider já moveu o
            // valor neste despacho; desfaz e gasta o dedo até ele
            // soltar e tocar de novo.
            m_RejectedPointers.Add(eventData.pointerId);
            RestoreOwnerValue();
        }

        private void RestoreOwnerValue()
        {
            // value= só notifica se mudar: restaurar dispara o
            // onValueChanged de volta (opacidade/tamanho do elemento
            // selecionado voltam junto), sem custo se nada saltou.
            if (Slider == null) return;
            if (!m_HasOwnerValue)
            {
                // Sem âncora lida ainda (gesto antes do primeiro
                // Update): adota o vigente em vez de restaurar p/ 0.
                AdoptOwnerValue();
                return;
            }
            // Sincronização legítima durante o gesto de outro dono
            // seguida do salto do intruso no mesmo despacho (ver
            // o resumo): a penúltima mudança da sequência é o
            // último valor sincronizado e vira a âncora (a última
            // é o salto) — restaurar p/ a âncora velha gravaria a
            // transparência anterior no elemento recém-selecionado,
            // e p/ a primeira sincronização idem quando houve duas
            // sincronizações no lote. Salto sozinho (1 mudança) e
            // salto com ressincronização de volta (sem geração nova
            // nem dono alheio na primeira) não entram aqui.
            // Geração nova não é o único sinal: sincronização
            // durante gesto alheio JÁ em curso (grip redimensionando
            // sincroniza o Tamanho a cada arrasto) tem a mesma
            // geração da âncora adotada no willRender do frame
            // anterior — exigir geração nova fazia o restaurar
            // voltar ao tamanho do frame anterior e brigar com o
            // resize a cada lote com os dois dedos se movendo. Sem
            // geração nova, o que separa sincronização+salto de
            // salto+ressincronização é a última mudança: no
            // segundo ela já voltou ao valor da âncora (o painel
            // ressincronizou p/ o valor real), no primeiro ela é
            // o salto, diferente da âncora velha.
            if (m_PendingCount >= 2 &&
                m_PendingClaimOwner != null &&
                !ReferenceEquals(m_PendingClaimOwner, this) &&
                (m_PendingGeneration != m_BaselineGeneration ||
                 m_PendingLastValue != m_OwnerValue))
                m_OwnerValue = m_PendingPreviousValue;
            if (Slider.value != m_OwnerValue)
            {
                m_RestoringValue = true;
                try { Slider.value = m_OwnerValue; }
                finally { m_RestoringValue = false; }
            }
            ClearPending();
        }

        // Roda do mouse/setas: o Slider já aplicou a mudança neste
        // despacho (mesmo objeto, construído antes). Com gesto em
        // curso (dedo neste seekbar, numa alça ou noutro seekbar)
        // ela é intrusa e é desfeita; sem gesto, é o dono
        // momentâneo e o valor dela vira a âncora.
        public void OnScroll(PointerEventData eventData) =>
            GuardNonPointerChange();

        public void OnMove(AxisEventData eventData) =>
            GuardNonPointerChange();

        private void GuardNonPointerChange()
        {
            EnsureSubscription();
            if (Slider == null) return;
            if (m_Pressed ||
                HudHandlePointerClaim.IsClaimedByOther(this))
                RestoreOwnerValue();
            else
                AdoptOwnerValue();
        }

        public void OnPointerUp(PointerEventData eventData) =>
            EndGesture(eventData);

        public void OnEndDrag(PointerEventData eventData) =>
            EndGesture(eventData);

        private void EndGesture(PointerEventData eventData)
        {
            // Só botão primário encerra: no mouse o pointerId é o
            // mesmo (-1) p/ todos os botões, então soltar o direito
            // no meio do arrasto com o esquerdo não pode derrubar a
            // posse (nem liberar um dedo gasto) do esquerdo.
            if (!HudHandlePointerClaim.IsPrimaryPointer(eventData))
                return;
            if (m_Pressed && eventData.pointerId == m_PointerId)
            {
                m_Pressed = false;
                HudHandlePointerClaim.Release(this, eventData.pointerId);
                // Valor vigente ao soltar (dono ou sincronização
                // posterior ao último arrasto) vira a âncora: dedo
                // gasto arrastando no mesmo despacho, antes do
                // Update, desfaz p/ ele, nunca p/ um valor velho.
                AdoptOwnerValue();
            }
            // Dedo gasto que soltou volta a poder tocar de novo.
            // (Release de intruso/gasto seria no-op: a reivindicação
            // só cai p/ o dono, conferido acima.) O registro gasto
            // das alças idem: soltou, o toque acabou.
            m_RejectedPointers.Remove(eventData.pointerId);
            HudHandlePointerClaim.ClearRejected(eventData.pointerId);
        }

        // Reivindica o clique no próprio seekbar: sem isto ele borbulha
        // para ancestrais do painel (o fundo bloqueador o pegaria, mas a
        // reivindicação aqui não depende da hierarquia do painel).
        public void OnPointerClick(PointerEventData eventData) { }

        private void OnEnable()
        {
            // Reativado (painel reaberto/minimizado) nunca herda um
            // "pressionado" de um gesto anterior cujo PointerUp se
            // perdeu com o objeto desativado no meio do arrasto.
            m_Pressed = false;
            m_PressAmount = 0f;
            // Posse de gesto anterior nunca sobrevive à reativação
            // (o OnDisable já soltou; isto cobre ativação sem
            // desativação pareada): dedo ainda na tela arrastando
            // cai no caminho de gasto, sem herdar o seekbar.
            HudHandlePointerClaim.Release(this);
            // Âncora nasce no valor vigente: sincronização feita com
            // o painel fechado (seleção/opacidade de outro elemento)
            // não pode ser desfeita como "salto de intruso" pelo
            // primeiro arrasto gasto depois de reabrir. E o
            // willRenderCanvases mantém a âncora no valor vigente
            // ao fim de cada frame, depois de qualquer LateUpdate
            // que sincronize (ver o resumo da classe); o -= antes
            // evita assinatura dupla se o OnEnable repetir sem
            // OnDisable pareado.
            Canvas.willRenderCanvases -= AdoptOwnerValue;
            Canvas.willRenderCanvases += AdoptOwnerValue;
            EnsureSubscription();
            AdoptOwnerValue();
            // Dim nasce no alvo: reabrir sem seleção (seekbar
            // desabilitado, ex. Opacidade) não pisca claro p/ só
            // esmaecer no Update seguinte; reabrir habilitado também
            // não herda o esmaecido da sessão anterior.
            m_Dim = Slider == null || Slider.interactable ? 1f : 0.45f;
            Apply();
        }

        private void OnDisable()
        {
            // Dono interrompido no meio do gesto fica gasto: reativar
            // com o dedo ainda na tela não ressuscita o arrasto dele
            // (mesma regra das alças, que soltam a reivindicação).
            if (m_Pressed) m_RejectedPointers.Add(m_PointerId);
            if (m_SubscribedSlider != null)
                m_SubscribedSlider.onValueChanged
                    .RemoveListener(OnSliderValueChanged);
            m_SubscribedSlider = null;
            ClearPending();
            Canvas.willRenderCanvases -= AdoptOwnerValue;
            HudHandlePointerClaim.Release(this);
            m_Pressed = false;
            m_PressAmount = 0f;
            Apply();
        }

        // Segundo plano/perda de foco com o painel aberto: idem
        // alças — o PointerUp cancelado pode nunca chegar e o
        // m_Pressed/reivindicação viravam dono fantasma (seekbar
        // desfazendo todo toque novo e bloqueando as alças até
        // fechar/reabrir). Dedo gasto até retocar, sem desativar
        // nem desassinar: assinatura/âncora seguem vivas p/ volta.
        private void OnApplicationPause(bool paused)
        {
            if (paused) ReleaseGestureOnBackground();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ReleaseGestureOnBackground();
        }

        private void ReleaseGestureOnBackground()
        {
            if (m_Pressed) m_RejectedPointers.Add(m_PointerId);
            HudHandlePointerClaim.ReleaseSpent(this);
            m_Pressed = false;
            m_PressAmount = 0f;
            Apply();
        }

        private void Update()
        {
            EnsureSubscription();
            // Seleção limpa no meio do gesto desabilita o seekbar sem
            // PointerUp novo: solta o estado de toque em vez de deixar
            // alça crescida/halo aceso sobre um slider morto — e o
            // dedo fica gasto, p/ não retomar o arrasto se o seekbar
            // reabilitar com ele ainda na tela.
            if (m_Pressed && (Slider == null || !Slider.interactable))
            {
                m_RejectedPointers.Add(m_PointerId);
                m_Pressed = false;
                HudHandlePointerClaim.Release(this, m_PointerId);
            }
            // Valor posto por fora (ex.: seleção trocada por outro
            // dedo sincroniza o seekbar, com ou sem dono na tela)
            // vira a nova âncora: o guarda multitoque só desfaz salto
            // de dedo intruso/gasto — que ele restaura no próprio
            // despacho, antes deste Update — nunca uma sincronização
            // legítima. Sem adotar também sem dono, um dedo gasto
            // ainda na tela desfaria a sincronização p/ o valor velho.
            AdoptOwnerValue();
            float pressTarget = m_Pressed ? 1f : 0f;
            float dimTarget = Slider == null || Slider.interactable ? 1f : 0.45f;
            if (Mathf.Approximately(m_PressAmount, pressTarget) &&
                Mathf.Approximately(m_Dim, dimTarget))
                return;
            float step = Time.unscaledDeltaTime * 10f;
            m_PressAmount = Mathf.MoveTowards(m_PressAmount, pressTarget, step);
            m_Dim = Mathf.MoveTowards(m_Dim, dimTarget, step);
            Apply();
        }

        private void LateUpdate()
        {
            // Sincronização legítima feita no Update do controller
            // (depois do Update daqui) entra na âncora ainda neste
            // frame: o toque intruso do frame seguinte, que pode
            // ser despachado antes do próximo Update daqui, desfaz
            // p/ o valor sincronizado, nunca p/ o de antes dele. O
            // willRenderCanvases (assinado no OnEnable) repete a
            // adoção depois de qualquer LateUpdate, inclusive o do
            // controller quando ele roda depois deste.
            AdoptOwnerValue();
        }

        private void Apply()
        {
            if (Knob != null)
            {
                float s = 1f + 0.14f * m_PressAmount;
                Knob.localScale = new Vector3(s, s, 1f);
            }
            if (Halo != null)
                Halo.color = new Color(1f, 1f, 1f,
                    0.48f * m_PressAmount * m_Dim);
            if (Fill != null)
                Fill.color = new Color(m_Dim, m_Dim, m_Dim,
                    0.94f + 0.06f * m_PressAmount);
            if (Track != null)
                Track.color = new Color(m_Dim, m_Dim, m_Dim, 1f);
        }
    }

    /// <summary>
    /// Fundo da tela de personalização: reivindica toques/arrastos fora das
    /// alças e dos botões para nada vazar para câmera/joystick/botões atrás.
    /// Não entra na reivindicação das alças de propósito: um dedo apoiado
    /// no fundo não pode bloquear outro dedo arrastando um elemento.
    ///
    /// Também reivindica os eventos que NÃO nascem de um toque e por isso
    /// borbulhariam para ancestrais do overlay (raiz do HUD/gameplay):
    /// scroll (roda do mouse sobre a personalização não pode virar
    /// zoom/troca de arma atrás), enter/exit (hover), o início de um
    /// arrasto potencial e drop. Como alças e sliders são descendentes
    /// do overlay, o scroll/hover sobre eles também termina aqui.
    /// </summary>
    internal sealed class HudCustomizeTouchBlocker : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerClickHandler,
        IPointerEnterHandler, IPointerExitHandler, IScrollHandler,
        IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler,
        IEndDragHandler, IDropHandler
    {
        // Toque fresco/soltar no fundo também encerra um registro
        // gasto das alças cujo PointerUp se perdeu (alça desativada
        // no meio do toque rejeitado): sem isto o pointerId ficava
        // bloqueado p/ um BeginDrag legítimo futuro. Só botão
        // primário — soltar o direito (mesmo pointerId do mouse)
        // não libera o esquerdo gasto.
        //
        // Mas o PointerDown BORBULHA (ExecuteHierarchy): alças,
        // grip e seekbars são descendentes do overlay, então este
        // handler também recebe, no mesmo despacho e DEPOIS da
        // alça, o toque que pousou nela. Limpar aqui sem olhar o
        // alvo apagava o registro de rejeitado que a alça acabara
        // de marcar p/ o segundo dedo: quando o dono soltava, o
        // OnBeginDrag tardio do segundo reivindicava a alça livre
        // e herdava arrastar/redimensionar com salto desde o
        // toque original — exatamente o que o registro existe p/
        // impedir. Toque que pousou num guarda utilizável (alça/
        // grip/seekbar) já foi decidido por ele (limpou o gasto
        // velho e marcou o novo, se rejeitado); só toque fora de
        // guarda — fundo, botão, alça desativada/inutilizável —
        // encerra registro gasto aqui.
        public void OnPointerDown(PointerEventData eventData)
        {
            if (!HudHandlePointerClaim.IsPrimaryPointer(eventData))
                return;
            GameObject target =
                eventData.pointerCurrentRaycast.gameObject ??
                eventData.pointerPressRaycast.gameObject;
            if (target != null && LandedOnGuard(target)) return;
            HudHandlePointerClaim.ClearRejected(eventData.pointerId);
        }

        private static bool LandedOnGuard(GameObject target)
        {
            HudDragHandle drag =
                target.GetComponentInParent<HudDragHandle>();
            if (drag != null && drag.enabled &&
                drag.gameObject.activeInHierarchy && drag.Usable)
                return true;
            HudResizeGrip grip =
                target.GetComponentInParent<HudResizeGrip>();
            if (grip != null && grip.enabled &&
                grip.gameObject.activeInHierarchy && grip.Usable)
                return true;
            HudSliderFeedback feedback =
                target.GetComponentInParent<HudSliderFeedback>();
            return feedback != null && feedback.enabled &&
                   feedback.gameObject.activeInHierarchy &&
                   feedback.Slider != null;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (HudHandlePointerClaim.IsPrimaryPointer(eventData))
                HudHandlePointerClaim.ClearRejected(eventData.pointerId);
        }
        public void OnPointerClick(PointerEventData eventData) { }
        public void OnPointerEnter(PointerEventData eventData) { }
        public void OnPointerExit(PointerEventData eventData) { }
        public void OnScroll(PointerEventData eventData) { }
        public void OnInitializePotentialDrag(PointerEventData eventData) { }
        public void OnBeginDrag(PointerEventData eventData) { }
        public void OnDrag(PointerEventData eventData) { }
        public void OnEndDrag(PointerEventData eventData) { }
        public void OnDrop(PointerEventData eventData) { }
    }
}
