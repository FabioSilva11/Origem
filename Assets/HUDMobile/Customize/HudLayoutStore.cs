using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Origem.HudMobile.Customize
{
    /// <summary>
    /// Layout personalizado de UM elemento do HUD: deslocamento (offset) em px
    /// de canvas de referência (1672×941) a partir da posição original do
    /// elemento + escala relativa ao tamanho original (1 = padrão) + opacidade
    /// (alpha, 1 = totalmente opaco; o slider "Opacidade" da tela de
    /// personalização — pedido do Fabio, fase 2).
    /// Offset/escala relativos (e não posição absoluta) fazem o layout
    /// sobreviver a mudanças de resolução/proporção/safe area: as âncoras
    /// originais de cada módulo continuam valendo, só somamos o deslocamento.
    /// </summary>
    public struct HudElementLayout
    {
        public Vector2 Offset;
        public float Scale;
        public float Alpha;

        public HudElementLayout(Vector2 offset, float scale, float alpha = 1f)
        {
            Offset = offset;
            Scale = scale;
            Alpha = alpha;
        }

        public static HudElementLayout Default =>
            new HudElementLayout(Vector2.zero, 1f, 1f);

        public bool IsDefault =>
            Mathf.Abs(Offset.x) < 0.01f && Mathf.Abs(Offset.y) < 0.01f &&
            Mathf.Abs(Scale - 1f) < 0.001f && Mathf.Abs(Alpha - 1f) < 0.001f;
    }

    /// <summary>
    /// Persistência do layout personalizado do HUD (Frente 7, fase 2).
    /// Guarda offset+escala+opacidade por id de elemento em PlayerPrefs
    /// (chaves "HudMobile.Layout.v1.&lt;id&gt;.x/.y/.s/.a"; layouts salvos antes
    /// da opacidade não têm ".a" e leem 1 = opaco). Quem aplica no HUD é o
    /// <see cref="HudCustomizeController"/>, que localiza os elementos por
    /// nome/caminho na hierarquia (ver <see cref="HudElementCatalog"/>) sem
    /// editar os módulos das outras frentes.
    ///
    /// Piso EFETIVO grupo×slot (Frente 22): CanvasGroup aninhado multiplica
    /// alpha e escala aninhada multiplica tamanho, então os pisos
    /// individuais sozinhos não bastam — inventário rápido a 15% × slot a
    /// 15% = 2,25% (invisível, mas o toque continua capturando: alpha de
    /// CanvasGroup não bloqueia raycast) e escala 0,60 × 0,60 = 0,36
    /// (slot de 72×58px vira ~26×21px, alvo de toque inviável). Por isso
    /// a LEITURA também limita o FILHO pelo layout salvo do grupo pai
    /// conhecido (ParentIdOf), de modo que o PRODUTO aplicado nunca
    /// fique abaixo de
    /// <see cref="MinEffectiveAlpha"/>/<see cref="MinEffectiveScale"/>.
    /// Elemento não aninhado não é afetado (mantém 15%/60% próprios) e o
    /// alpha da raiz do HUD (mostrar/esconder em menus, 0 ou 1) fica fora
    /// de propósito: piso ali manteria o HUD visível onde ele deve sumir.
    /// Chaves e migração intactas: nenhum formato novo.
    ///
    /// O piso efetivo vale SÓ NA LEITURA (<see cref="Get"/>/
    /// <see cref="GetAlpha"/>/<see cref="Sanitize(string,HudElementLayout)"/>/
    /// <see cref="SanitizeEffective"/>), nunca na gravação: <see cref="Set"/>
    /// persiste o valor LÓGICO do jogador (só com o piso individual) e
    /// gravar o grupo NÃO regrava os slots. Assim, baixar o grupo eleva o
    /// slot apenas no valor lido/aplicado; subir o grupo de volta devolve
    /// o slot exatamente ao valor salvo dele, sem reajuste e sem perda.
    /// Quem mantém um layout lógico em memória (ex.: o Current do editor)
    /// deve carregá-lo com <see cref="GetSaved"/> e aplicar a cópia
    /// efetiva na tela — carregar com <see cref="Get"/> e regravar esse
    /// valor materializaria a elevação e destruiria o valor do jogador.
    ///
    /// A mira fica fora do catálogo e desta loja, com a MESMA regra de
    /// token do catálogo/controlador/alças/módulo (não só os aliases
    /// históricos "crosshair"/"reticle"/"player-reticle"/
    /// "reticle-container"): "mira(s)"/"reticulo(s)"/"reticula(s)"/
    /// "reticule(s)"/"aimpoint"/"cross-hair"/"mirinha"/"gunsight"/
    /// "ironsight"/"sight" (inclusive partido, "si-ght"/
    /// "s-1-ght", com o dígito/símbolo ambíguo como token
    /// próprio valendo a letra ou só inserido) e disfarces
    /// de separador/camelCase/caixa/acento/dígito ou símbolo leet
    /// inserido ("mi1ra") ou disfarçado de letra (6/9=g, 1=i/l,
    /// @=a, #=h, (=c, £=l: "6unsight", "retic1e", "mir@",
    /// "cross#air", "(rosshair")/Unicode (homóglifo, inclusive
    /// ambíguo pelas duas leituras: μ/µ=m/u em "gμnsight",
    /// р=p/r, с=c/s; pré-composto acentuado, small caps,
    /// cercada, modificadora, subscrita, cherokee/lisu,
    /// matemático, dígito de outro sistema) também são a mira
    /// aqui — leitura devolve o
    /// padrão, gravação nunca persiste (só apaga um eventual
    /// resíduo legado) — ver
    /// <see cref="PurgeLegacyCrosshairLayout"/>. Sem isto, um Set/Get
    /// direto em "mira" por fora do catálogo persistiria e aplicaria
    /// layout da mira mesmo com catálogo/controlador barrando a entrada.
    /// O botão de mirar ("aim-button"/"mirar", inclusive "mirar1")
    /// NÃO é a mira e segue personalizável.
    /// Os ids existentes são estáveis e não mudam com esta regra;
    /// variante de grafia do grupo/slots conhecidos ("Slot-Medkit",
    /// inclusive leet/Unicode/inserido/sufixo, combinados no mesmo
    /// id: "slot-medk1t", "qu1ck-inventory", "slot-medkit1",
    /// "slot-medk1t1", "qu1ck-inventory1") aponta p/ a chave
    /// canônica, p/ não escapar do piso efetivo sob uma chave
    /// separada.
    /// </summary>
    public static class HudLayoutStore
    {
        /// <summary>Menor escala permitida (60% do tamanho original).</summary>
        public const float MinScale = 0.60f;

        /// <summary>Maior escala permitida (160% do tamanho original).</summary>
        public const float MaxScale = 1.60f;

        /// <summary>
        /// Menor opacidade permitida (15%): o controle fica bem transparente,
        /// mas nunca some de vez a ponto de o jogador não achá-lo para tocar
        /// (nem de perdê-lo na tela de personalização).
        /// </summary>
        public const float MinAlpha = 0.15f;

        /// <summary>Maior opacidade permitida (100% = totalmente opaco).</summary>
        public const float MaxAlpha = 1f;

        /// <summary>
        /// Maior deslocamento horizontal permitido (px do canvas de
        /// referência 1672×941): atravessar a tela inteira a partir
        /// de qualquer âncora. Offset finito além disso (resíduo/
        /// corrupção, ex. 1e30) persistia e perdia o elemento fora
        /// da tela p/ sempre, furando na prática os pisos de
        /// tamanho/opacidade — o controle sumia do mesmo jeito.
        /// </summary>
        public const float MaxOffsetX = 1672f;

        /// <summary>Maior deslocamento vertical permitido (ver MaxOffsetX).</summary>
        public const float MaxOffsetY = 941f;

        /// <summary>
        /// Menor opacidade EFETIVA permitida p/ elemento aninhado num grupo
        /// personalizável: o produto grupo×slot nunca fica abaixo do mesmo
        /// piso de um elemento sozinho (15%). Ex.: grupo a 15% força o slot
        /// a 100% (0,15 × 1 = 0,15); grupo a 50% permite slot até 30%.
        /// </summary>
        public const float MinEffectiveAlpha = MinAlpha;

        /// <summary>
        /// Menor escala EFETIVA permitida p/ elemento aninhado: o produto
        /// grupo×slot nunca fica abaixo de 60% do tamanho original (slot
        /// de 72×58px na referência fica ≥ ~43×35px, área de toque ~43px
        /// de altura com a HitArea). Ex.: grupo a 60% força o slot a 100%.
        /// </summary>
        public const float MinEffectiveScale = MinScale;

        private const string KeyPrefix = "HudMobile.Layout.v1.";

        // Mira central: fora do catálogo, nunca personalizável (sempre no
        // centro, tamanho/opacidade padrão). A loja rejeita o id em
        // leitura/gravação p/ nenhum caminho novo ressuscitá-la; o único
        // uso restante é apagar resíduo legado (PurgeLegacyCrosshairLayout).
        // A rejeição NÃO é só esta lista: IsCrosshairId aplica a mesma
        // regra de token do catálogo/controlador/alças/módulo (mira(s),
        // reticulo(s), reticula(s), aimpoint, cross-hair, mirinha,
        // gunsight, ironsight, sight inteiro ou partido, colados/
        // camelCase/acento/caixa/dígito/símbolo/Unicode), senão um
        // Set/Get direto num alias fora da
        // lista persistiria/aplicaria layout da mira por fora do
        // catálogo — era o caso de "reticula"/"gunsight"/"ironsight",
        // que o controlador/alças já barravam e a loja ainda gravava.
        // Esta lista é só o conjunto de chaves legadas conhecidas que a
        // purga apaga nominalmente (aliases históricos + os que o
        // controlador purga um a um na construção, p/ a loja garantir
        // sozinha mesmo sem o controlador); "aim-button" (botão de
        // mirar) NÃO entra em nenhuma das duas.
        private const string CrosshairId = "crosshair";

        private static readonly string[] CrosshairIds =
        {
            CrosshairId, "reticle", "player-reticle", "reticle-container",
            "mira", "miras", "crosshairs", "reticles",
            "reticulo", "reticulos", "aimpoint", "cross-hair",
            "reticula", "reticulas", "retícula", "retículas",
            "player-reticula", "reticula-container",
            "reticule", "reticules", "player-reticule",
            "reticule-container", "aimpoints",
            "player-crosshair", "crosshair-container",
            "player-mira", "mira-container",
            "player-sight", "sight-container",
            "mirinha", "mirinhas", "mi-ra",
            "player-mirinha", "mirinha-container",
            "mira-central", "central-mira",
            "cross-hairs", "aim-point", "sight", "sights",
            "gunsight", "gunsights", "gun-sight", "gun-sights",
            "player-gunsight", "gunsight-container",
            "ironsight", "ironsights", "iron-sight", "iron-sights",
            "player-ironsight", "ironsight-container",
            // Sinônimos/aliases que persistiam: "xhair" (gíria
            // comum p/ crosshair), ponto central ("aimdot"/
            // "centerdot"), "graticule/graticula" (retículo),
            // "crosswire" (fios do retículo), "sightline" e
            // "mirilla" (ES)/"mirino" (IT).
            "xhair", "xhairs", "x-hair", "x-hairs",
            "player-xhair", "xhair-container",
            "aimdot", "aimdots", "aim-dot", "aim-dots",
            "centerdot", "centerdots", "center-dot",
            "centredot", "centredots", "centre-dot",
            "graticule", "graticules", "graticula", "graticulas",
            "crosswire", "crosswires", "cross-wire", "cross-wires",
            "sightline", "sightlines", "sight-line", "sight-lines",
            "mirilla", "mirillas", "mirino", "mirinos",
            // Mira/acessório de arma que o catálogo já barrava
            // (ForbiddenTokens/GluedForbiddenTerms) e a loja
            // ainda gravava/lia: "scope"/"optic"/"red-dot"
            // persistiam por Set/Get direto e o resíduo deles
            // escapava desta purga. "escopeta"/"telescope"/
            // "optical"/"microscope" NÃO são a mira e passam
            // (scope/optic só token inteiro, partido ou nos
            // compostos de HUD — ver HasCrosshairToken).
            "scope", "scopes", "scoped", "optic", "optics",
            "reddot", "reddots", "red-dot",
        };

        // Únicas palavras com "mira" permitidas: o BOTÃO de mirar e
        // derivados (mesma whitelist do catálogo/controlador/alças).
        // Da mais longa p/ a mais curta (mesma ordem do
        // controlador/alças): a remoção no texto plano não pode
        // comer um prefixo e deixar resto que vire "mira".
        private static readonly string[] MiraWhitelist =
        {
            "mirando", "mirantes", "miradores", "miradas",
            "mirante", "mirador", "mirada", "mirar",
        };

        // Grupo personalizável que contém slots também personalizáveis
        // (catálogo: HealthInventory/InventarioRapido/SlotKitMedico etc.).
        // É o único aninhamento grupo×slot do catálogo atual; se outro
        // surgir, registrar em ParentIdOf/ChildIdsOf.
        private const string QuickInventoryId = "quick-inventory";

        private static readonly string[] QuickInventorySlotIds =
        {
            "slot-medkit", "slot-energy", "slot-grenade",
        };

        // Memo de sessão das purgas de resíduo: ids cuja ausência
        // nas PlayerPrefs já foi confirmada (ou que acabaram de ser
        // apagados) NESTE processo, e se a varredura completa dos
        // aliases da mira já rodou. Sem isto a construção do HUD
        // congelava: PurgeLegacyCrosshairLayout + PurgeLegacyLayout
        // p/ cada alias (~110 no controlador), cada um via
        // Set/Reset da mira varrendo TODOS os aliases de novo, eram
        // ~12,2 milhões de chamadas PlayerPrefs (HasKey/DeleteKey)
        // e ~24s só de CPU num harness isolado — no aparelho, com
        // JNI por chamada, é freeze/ANR na abertura. A loja é a
        // única escritora das chaves "HudMobile.Layout.v1.*" no
        // processo (Set invalida o id que grava) e resíduo legado
        // é de versão anterior, anterior ao processo: a primeira
        // varredura continua completa e idêntica; as repetições é
        // que não refazem o trabalho. Resíduo injetado por fora da
        // loja no meio da sessão nunca é lido/aplicado (Get da
        // mira devolve o padrão) e sai na próxima abertura.
        private static readonly HashSet<string> ConfirmedAbsentIds =
            new HashSet<string>();
        private static bool CrosshairSweepDone;
        private static bool CrosshairSweepUnsaved;

        /// <summary>
        /// Disparado quando um layout é gravado/removido (id do elemento).
        /// Gravar/remover o GRUPO também dispara p/ cada slot filho: o
        /// valor salvo do slot não muda, mas o valor EFETIVO dele (piso
        /// grupo×slot) muda junto, e quem aplica precisa reler.
        /// </summary>
        public static event Action<string> Changed;

        /// <summary>
        /// Layout EFETIVO do elemento p/ aplicar na tela: o valor salvo
        /// com o piso grupo×slot imposto na leitura (filho de grupo é
        /// elevado até o produto atingir o piso; ver cabeçalho da classe).
        /// Não altera nada nas PlayerPrefs — o valor lógico do jogador
        /// continua salvo e volta a valer sozinho se o grupo subir.
        /// Sem layout salvo devolve o padrão (1/1: o produto com o grupo
        /// é o próprio grupo, já ≥ piso efetivo). A mira devolve
        /// sempre o padrão (mira fora do catálogo).
        /// </summary>
        public static HudElementLayout Get(string elementId)
        {
            if (string.IsNullOrEmpty(elementId) || IsBlankId(elementId) ||
                IsCrosshairId(elementId))
                return HudElementLayout.Default;
            elementId = CanonicalKnownId(elementId);
            if (!HasSavedKeys(elementId)) return HudElementLayout.Default;
            // Inclusive layout antigo gravado antes desta regra: elevado
            // só nesta leitura, sem reescrever as chaves aqui nem depois.
            return Sanitize(elementId, ReadSaved(elementId));
        }

        /// <summary>
        /// Layout LÓGICO salvo do elemento (o valor do jogador), só com o
        /// saneamento individual — SEM o piso efetivo grupo×slot. É a
        /// leitura p/ quem mantém o layout em memória e regrava depois
        /// (ex.: Current/snapshot do editor, sliders): usar <see cref="Get"/>
        /// nesse ciclo materializaria a elevação do piso na próxima
        /// gravação. P/ aplicar na tela, passe o resultado por
        /// <see cref="SanitizeEffective"/> com o grupo atual, ou use
        /// <see cref="Get"/> direto. Padrão se nunca personalizado ou se
        /// for a mira (fora do catálogo).
        /// </summary>
        public static HudElementLayout GetSaved(string elementId)
        {
            if (string.IsNullOrEmpty(elementId) || IsBlankId(elementId) ||
                IsCrosshairId(elementId))
                return HudElementLayout.Default;
            elementId = CanonicalKnownId(elementId);
            if (!HasSavedKeys(elementId)) return HudElementLayout.Default;
            return Sanitize(ReadSaved(elementId));
        }

        /// <summary>
        /// True se há layout salvo p/ o elemento. A mira devolve sempre
        /// false (fora do catálogo; resíduo legado dela é assunto só do
        /// <see cref="PurgeLegacyCrosshairLayout"/>).
        /// </summary>
        public static bool HasSavedLayout(string elementId)
        {
            return !string.IsNullOrEmpty(elementId) &&
                   !IsBlankId(elementId) &&
                   !IsCrosshairId(elementId) &&
                   HasSavedKeys(CanonicalKnownId(elementId));
        }

        private static bool HasSavedKeys(string elementId)
        {
            // Qualquer uma das 4 chaves, não só ".s": resíduo parcial
            // (gravação interrompida, versão antiga só com ".a"/".x")
            // lia como "nunca personalizado" e — pior — sobrevivia à
            // PurgeLegacyLayout, que desistia sem ".s". ReadSaved já
            // completa a chave que falta com o padrão (0/0/1/1).
            string key = KeyPrefix + elementId;
            return PlayerPrefs.HasKey(key + ".x") ||
                   PlayerPrefs.HasKey(key + ".y") ||
                   PlayerPrefs.HasKey(key + ".s") ||
                   PlayerPrefs.HasKey(key + ".a");
        }

        private static bool IsCrosshairId(string elementId)
        {
            return CrosshairCanonicalId(elementId) != null ||
                   HasCrosshairToken(elementId);
        }

        // Id sem letra nem dígito nenhum ("   ", "---", "...",
        // só filler/emoji): não é elemento de catálogo nenhum e
        // persistia sob chave própria ("HudMobile.Layout.v1.   .x").
        // Leitura devolve o padrão e gravação só apaga resíduo,
        // como a mira. Id vazio/nulo mantém o comportamento de
        // sempre (quem chama já o trata).
        private static bool IsBlankId(string elementId)
        {
            if (string.IsNullOrEmpty(elementId)) return false;
            foreach (char c in NormalizeIdText(elementId))
                if (char.IsLetterOrDigit(c)) return false;
            return true;
        }

        // Formas blank determinísticas: Set("...") só apagava o
        // exato/sem-espaços e o resíduo sob "   "/"---" ficava
        // órfão p/ sempre (nunca lido, como o da mira).
        private static readonly string[] BlankIds =
        {
            " ", "  ", "   ", "\t", "\n", "\t\t",
            "-", "--", "---", "_", "__", "___",
            ".", "..", "...", " - ", " _ ", " . ",
        };

        private static bool DeleteBlankVariants(string elementId)
        {
            var done = new HashSet<string>();
            bool existed = DeleteSavedOnce(done, elementId);
            string trimmed = elementId.Trim();
            if (trimmed.Length > 0)
                existed |= DeleteSavedOnce(done, trimmed);
            for (int i = 0; i < BlankIds.Length; i++)
                existed |= DeleteSavedOnce(done, BlankIds[i]);
            return existed;
        }

        /// <summary>
        /// Id canônico da mira p/ alias legado conhecido recebido, ou
        /// null se não é um deles. Sem caixa e sem espaços nas pontas:
        /// " Crosshair " também não pode virar layout salvo sob outra
        /// chave. Nenhum id estável do catálogo tem espaços, então o
        /// trim não alcança elemento legítimo. Alias fora da lista
        /// ("MÍRA", "guns1ght") não tem canônico, mas
        /// <see cref="IsCrosshairId"/> ainda o rejeita pela regra de
        /// token.
        /// </summary>
        private static string CrosshairCanonicalId(string elementId)
        {
            if (string.IsNullOrEmpty(elementId)) return null;
            string trimmed = elementId.Trim();
            for (int i = 0; i < CrosshairIds.Length; i++)
                if (string.Equals(trimmed, CrosshairIds[i],
                        StringComparison.OrdinalIgnoreCase))
                    return CrosshairIds[i];
            return null;
        }

        /// <summary>
        /// Mesma regra de token do catálogo/controlador/alças/módulo,
        /// restrita aos termos da mira, sem ficar atrás de nenhum:
        /// token inteiro (separado por não-alfanumérico, camelCase e
        /// letra↔dígito, sem caixa nem acento) crosshair(s)/
        /// reticle(s)/reticulo(s)/reticula(s)/reticule(s)/mira(s)/aimpoint/
        /// gunsight(s)/ironsight(s)/sight(s) — "sight" só inteiro
        /// ("insight" passa) —, token começando por "mira"/"mirinh"
        /// fora da whitelist do botão ("mirinha", "miracentral",
        /// "mira2"), termo inequívoco colado entre separadores ou
        /// num token maior ("cross-hair", "CrossHair",
        /// "crosshaircontainer", "myreticle", "reticulocentral",
        /// "aim-point", "gun-sight", "iron-sight", "mi-ra":
        /// comparados no texto só-alfanumérico), "sight" partido
        /// entre tokens vizinhos ("si-ght", "sigh-t", "siGht",
        /// "s1-ght", "si-ght1" — regra das alças/módulo que a loja
        /// não tinha: "si-ght" persistia aqui; idem dígito/símbolo
        /// ambíguo como token próprio, valendo a letra que falta
        /// ou só inserido entre os vizinhos: "s-1-ght"/
        /// "si-1-ght"/"si-!-ght"/"sigh-7"/"si1-ght" persistiam
        /// aqui) e dígito inserido
        /// no meio do termo ("cross2hair", "mi2ra", "si2ght": o
        /// texto plano também é comparado sem os dígitos que não
        /// são disfarce de letra). Dígito disfarçado de letra conta
        /// como a letra (0=o, 1=i/l, 3=e, 4=a, 5=s, 6=g, 7=t/l,
        /// 9=g/q: "m1ra"/"cr0sshair"/"ret1cula"/"retic1e"/
        /// "re7icu7e"/"guns1ght"/"51ght" não furam; id comum com
        /// dígito como "slot1" não vira mira), idem símbolo leet
        /// (@=a, $/§=s, !=i/l, |=i/l, +=t, €=e, ¢/(/<=c, #=h,
        /// £=l, ¥=y: "mir@"/"$ight"/"m!ra"/"cr0$$hair"/
        /// "aimpoin+"/"(rosshair"/"cross#air"/"retic£e"), mas
        /// dígito/símbolo no FIM do token é sufixo, não letra:
        /// "sight1"/"sight0"/"sights1" são a mira (antes o 1 virava
        /// "i" e "sighti" escapava) e "mirar1"/"mirada1" continuam
        /// o BOTÃO (antes o prefixo "mira" os barrava por engano).
        /// Homóglifo ambíguo vale pelas duas leituras que imita
        /// (μ/µ=m/u: "μira"/"gμnsight"; р=p/r: "miрa"; с=c/s:
        /// "сight"; н/Η=h/n; υ/у=u/y; σ=o/s; ω=w/o; մ=m/u;
        /// ս=u/s; ո=n/u/o; и=i/n/u; г=r/g; л=l/n; γ=r/y;
        /// ν=v/n; ɣ=r/g), decididas caractere a caractere no
        /// CharMatchesAlias, como no módulo/controlador.
        /// "aim-button"/"mirar"/"BotaoMirar" (o BOTÃO) e ids
        /// estáveis como "minimap" não casam. Roda só em
        /// leitura/gravação de layout (construção, edição, salvar),
        /// nunca por frame.
        /// </summary>
        private static bool HasCrosshairToken(string elementId)
        {
            if (string.IsNullOrEmpty(elementId)) return false;
            // Homóglifo ambíguo (μ=m/u, р=p/r, с=c/s...) fica como
            // placeholder no texto normalizado e quem decide a
            // leitura é CharMatchesAlias, caractere a caractere —
            // escolher uma leitura só (ou testar as duas do μ e
            // nenhuma das outras) deixava "miрa"/"сight"/
            // "guнsight" persistirem aqui mesmo barrados no
            // módulo/controlador.
            return HasCrosshairTokenNormalized(
                NormalizeIdText(elementId));
        }

        private static bool HasCrosshairTokenNormalized(string normalized)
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
            // Formas de cada token p/ o "sight" partido (ver
            // FlushCrosshairToken/SplitCrosshairToken): cheia, sem o
            // sufixo dígito/símbolo e só-letras. Token só de
            // dígito/símbolo também entra: ele é ambíguo — pode
            // ser a letra que falta ("s-1-ght": 1 = i) ou só um
            // inserido entre os vizinhos ("si-1-ght", "si-2-ght",
            // "si-!-ght") — e descartá-lo fazia "s-1-ght"
            // persistir aqui.
            var tokenForms = new List<string[]>();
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
                            tokenForms))
                        return true;
                    token.Length = 0;
                }
                if (tokenChar)
                {
                    token.Append(c);
                    glued.Append(LowerAliasChar(c));
                    prevDigit = digit;
                }
                if (i < normalized.Length && char.IsLetter(c))
                    lettersOnly.Append(LowerAliasChar(c));
            }
            // "sight" partido por separador/camelCase/dígito/
            // símbolo ("si-ght", "siGht", "s1-ght", "s-1-ght",
            // "si-!-ght", "si-ght1", "si-2-ght", "sigh-7"):
            // concatenação de tokens vizinhos formando sight/sights
            // é a mira. Começar num token e terminar noutro separa
            // isto de "insight"/"oversight" (sight dentro de um
            // token só) e de "ins-ight" (a junção é "insight").
            // Idem "scope"/"optic" partidos ("sco-pe", "op-tic",
            // "sc0-pe"): o termo colado solto pegaria "escopeta"/
            // "microscope"/"optical", mas partido entre tokens
            // vizinhos ele é inequívoco.
            if (SplitCrosshairToken(tokenForms)) return true;
            string flat = glued.ToString();
            if (GluedHasCrosshairTerm(flat)) return true;
            // Dígito/símbolo inserido no meio, leet ou não
            // ("cross2hair", "mi1ra", "mi!ra", "cro0sshair"): sem
            // dígito/símbolo nenhum o termo volta a aparecer colado.
            // "mirar1"/"aim-button" seguem passando: só-letras é
            // "mirar" (whitelist) e "aimbutton" (não é termo).
            return lettersOnly.Length != flat.Length &&
                   GluedHasCrosshairTerm(lettersOnly.ToString());
        }

        private static bool GluedHasCrosshairTerm(string flat)
        {
            if (ContainsAlias(flat, "crosshair") ||
                ContainsAlias(flat, "reticle") ||
                ContainsAlias(flat, "reticulo") ||
                ContainsAlias(flat, "reticula") ||
                ContainsAlias(flat, "reticule") ||
                ContainsAlias(flat, "aimpoint") ||
                ContainsAlias(flat, "gunsight") ||
                ContainsAlias(flat, "ironsight") ||
                ContainsAlias(flat, "xhair") ||
                ContainsAlias(flat, "aimdot") ||
                ContainsAlias(flat, "centerdot") ||
                ContainsAlias(flat, "centredot") ||
                ContainsAlias(flat, "graticule") ||
                ContainsAlias(flat, "graticula") ||
                ContainsAlias(flat, "crosswire") ||
                ContainsAlias(flat, "sightline") ||
                ContainsAlias(flat, "mirilla") ||
                ContainsAlias(flat, "mirino") ||
                ContainsAlias(flat, "reddot"))
                return true;
            // "scope"/"optic" colados só nos compostos de HUD
            // inequívocos (mesma lista do catálogo): o termo
            // solto no texto plano pegaria "escopeta"/
            // "telescope"/"microscope"/"optical", que são
            // legítimos. Token inteiro ("scope", "player-scope")
            // e partido ("sco-pe") caem em FlushCrosshairToken/
            // SplitCrosshairToken.
            if (ContainsAlias(flat, "scopebar") ||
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
                ContainsAlias(flat, "opticcard"))
                return true;
            // "mi-ra" idem, mas "mirar" (botão) contém "mira": tira
            // as palavras permitidas antes de procurar o resto.
            // A remoção também é por alias: "m1rar" é o botão
            // disfarçado e sai inteiro, sem deixar "mira" p/ trás.
            foreach (string allowed in MiraWhitelist)
                flat = RemoveAliasOccurrences(flat, allowed);
            return ContainsAlias(flat, "mira") ||
                   ContainsAlias(flat, "mirinh");
        }

        // Casamento por alias (mesma regra do módulo/controlador):
        // o caractere do texto plano/token — dígito, símbolo leet
        // ou placeholder de homóglifo ambíguo, todos crus — pode
        // ser a letra do termo pelas leituras que ele imita
        // (1/!/| = i E l: "retic1e"; 7 = t E l: "re7icu7e";
        // р = p E r; с = c E s, inclusive as duas no mesmo termo:
        // "сroсshair"). Letra comum só casa consigo mesma (já vem
        // sem caixa/acento do NormalizeIdText).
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
                case '{': case '[': case '}': case '>':
                    return termChar == 'c';
                case ']':
                    return termChar == 'c' || termChar == 'i' ||
                           termChar == 'l';
                case '^': return termChar == 'a';
                case '~': return termChar == 's';
                case '/': case '\\':
                    return termChar == 'i' || termChar == 'l';
                case '\u00A3': return termChar == 'l';
                case '\u00A5': return termChar == 'y';
                // Barra quebrada/exclamação invertida (=i/l),
                // adaga (=t), grau (=o) e sinais de × (=x, em
                // "×hair"): "m¦ra"/"m¡ra"/"sigh†"/"cr°sshair"/
                // "×hair" persistiam — não eram letra, dígito
                // nem símbolo leet conhecido, então sumiam do
                // texto plano e quebravam o termo.
                case '\u00A6':
                    return termChar == 'i' || termChar == 'l';
                case '\u00A1': return termChar == 'i';
                case '\u2020': case '\u2021':
                    return termChar == 't';
                case '\u00B0': return termChar == 'o';
                case '\u00D7': case '\u2715': case '\u2716':
                case '\u2573': case '\u2A2F':
                    return termChar == 'x';
                case '\u03BC': // μ/µ = m/u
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
                case '\u03C6': // φ/Φ/ф = o/p ("aimpφint")
                    return termChar == 'o' || termChar == 'p';
                default: return false;
            }
        }

        private static bool MatchesAliasAt(string text, int start,
            string term)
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
            return text.Length == term.Length &&
                   MatchesAliasAt(text, 0, term);
        }

        private static string RemoveAliasOccurrences(string text,
            string term)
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

        // Minúscula p/ a forma plana/token, preservando o Η
        // maiúsculo: o placeholder dele é a própria maiúscula
        // (a minúscula η já normaliza p/ 'n' e perderia a
        // leitura 'h' de "sighΗ").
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

        // Avalia um token cru e registra as formas dele p/ o
        // "sight" partido. True se o token é a mira.
        private static bool FlushCrosshairToken(string raw,
            List<string[]> tokenForms)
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
            string stripped = LowerAliasText(raw.Substring(0, end));
            string full = LowerAliasText(raw);
            var letters = new StringBuilder(raw.Length);
            foreach (char c in raw)
                if (char.IsLetter(c))
                    letters.Append(LowerAliasChar(c));
            string lettersText = letters.ToString();
            // Formas p/ o "sight" partido, TODAS as leituras do
            // token: cheia ("s1" vale "si" por alias; "1" vale
            // "i" em "s-1-ght"), sem sufixo ("si1" -> "si",
            // "ght1" -> "ght": a forma sem sufixo do PRIMEIRO
            // token também conta — "si1-ght" escapava quando só
            // os tokens seguintes eram despidos) e só-letras
            // ("s1i" -> "si", dígito inserido). Token sem letra
            // nenhuma é ambíguo: além da cheia, vale vazio
            // (inserido entre vizinhos: "si-1-ght"/"si-2-ght"/
            // "si-!-ght") e cada caractere sozinho ("11"/"!!"
            // valem um "1"/"!" = i, o resto é inserido).
            var forms = new List<string>();
            AddTokenForm(forms, full);
            AddTokenForm(forms, stripped);
            AddTokenForm(forms, lettersText);
            if (lettersText.Length == 0)
            {
                AddTokenForm(forms, string.Empty);
                foreach (char c in raw)
                    AddTokenForm(forms,
                        LowerAliasChar(c).ToString());
            }
            // Token MISTO dígito/símbolo+letra entre os vizinhos
            // também é ambíguo: vale vazio (inserido inteiro:
            // "si-1a-ght") e cada dígito/símbolo sozinho (a letra
            // que falta, com a letra do token inserida:
            // "s-1a-ght" = s + 1(i) + ght). Sem isto essas duas
            // grafias persistiam. Token de um caractere só idem
            // vazio ("si-x-ght": o x é só inserido entre si/ght).
            // Token só de letras TAMBÉM vale vazio no partido:
            // "si-xy-ght"/"si-foo-ght"/"s-xy-ight" persistiam
            // (só o token de 1 letra ou misto era pulável), e
            // si/ght não são palavras — quem monta "sight" com
            // pedaços separados por outro token é a mira.
            // "insight"/"oversight" (um token só) e
            // "design-height" (nenhum pedaço é prefixo de
            // sight) continuam passando: o DP exige 2+ tokens
            // e prefixo válido a cada passo.
            bool hasDigitOrSymbol = false;
            foreach (char c in raw)
                if (!char.IsLetter(c)) hasDigitOrSymbol = true;
            AddTokenForm(forms, string.Empty);
            if (hasDigitOrSymbol)
                foreach (char c in raw)
                    if (!char.IsLetter(c))
                        AddTokenForm(forms,
                            LowerAliasChar(c).ToString());
            tokenForms.Add(forms.ToArray());
            if (IsCrosshairWord(stripped)) return true;
            // Dígito/símbolo disfarçado DENTRO do token ("s1ght",
            // "$ight", "m!ra", "mir@", "51ght"): a forma cheia
            // leet é o termo exato. Só exato, não prefixo: o
            // prefixo "mira" já foi julgado na forma sem sufixo
            // ("mirar1" não pode cair aqui como "mirari").
            if (IsExactCrosshairWord(full)) return true;
            // Dígito/símbolo leet INSERIDO ("si1ght", "s!ight",
            // "mi1ra"): a forma leet ganha letra a mais ("siight")
            // e o termo some; só as letras do token o revelam.
            // Exato, p/ "insight" continuar passando.
            return lettersText.Length != raw.Length &&
                   IsExactCrosshairWord(lettersText);
        }

        private static void AddTokenForm(List<string> forms, string form)
        {
            if (!forms.Contains(form)) forms.Add(form);
        }

        // Termos partidos aceitos e a forma longa de cada um p/
        // a poda por prefixo (a forma longa cobre o singular:
        // prefixo de "sights" também é caminho p/ "sight").
        private static readonly string[] SplitCrosshairTerms =
        {
            "sight", "sights", "scope", "scopes", "scoped",
            "optic", "optics",
        };

        private static readonly string[] SplitCrosshairLongForms =
        {
            "sights", "scoped", "optics",
        };

        // Termo partido entre tokens VIZINHOS, em qualquer forma
        // de cada token (ver FlushCrosshairToken): DP sobre os
        // prefixos parciais que ainda podem virar o termo por
        // alias (1/!/| = i, 5/$ = s, 6/9 = g, 7 = t, placeholder
        // ambíguo pelas duas leituras). Exigir 2+ tokens separa
        // isto de "insight"/"oversight"/"microscope" (termo
        // dentro de um token só, que passa) e o prefixo poda
        // "ins-ight" (começa "ins", nunca vira "sight"). O DP
        // testa as duas leituras do token ambíguo sem explodir:
        // parcial é só (texto ≤ 6, já usou 2+ tokens) e duplicata
        // cai no HashSet — "s-1-ght" (1 = i), "si-1-ght"/
        // "si-2-ght"/"si-!-ght" (inserido), "sigh-7" (7 = t),
        // "si1-ght" (sufixo do primeiro token) e "sco-pe"/
        // "op-tic" são a mira.
        private static bool SplitCrosshairToken(
            List<string[]> tokenForms)
        {
            var partials = new List<string>();
            var partialTokens = new List<int>();
            for (int i = 0; i < tokenForms.Count; i++)
            {
                var next = new List<string>();
                var nextTokens = new List<int>();
                var seen = new HashSet<string>();
                // Fontes: começar neste token ou estender um
                // parcial do token imediatamente anterior (tokens
                // vizinhos, sem pular nenhum — quem "pula" é a
                // forma vazia do token só-dígito/símbolo).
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
                        int tokens = used + 1;
                        if (tokens >= 2 &&
                            IsSplitCrosshairTerm(built))
                            return true;
                        string key = built + "|" +
                            (tokens >= 2 ? "2" : "1");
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

        private static bool IsSplitCrosshairTerm(string text)
        {
            foreach (string term in SplitCrosshairTerms)
                if (EqualsAlias(text, term)) return true;
            return false;
        }

        // O texto ainda pode virar um termo partido por alias?
        private static bool IsSplitTermPrefix(string text)
        {
            foreach (string term in SplitCrosshairLongForms)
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

        // Símbolo leet disfarçado de letra; '\0' p/ o resto.
        // Nenhum id estável usa estes símbolos, então o mapa não
        // alcança elemento legítimo ("aim-button" segue passando:
        // o hífen não é símbolo leet e "aimbutton" não é termo).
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
                // Mesmos símbolos do módulo/controlador, que a
                // loja não tinha: "(rosshair"/"cross#air"/
                // "retic£e" persistiam aqui. O retorno é só a
                // leitura principal (token/sufixo); quem decide
                // a letra no casamento é CharMatchesAlias.
                case '(': return 'c';
                case '<': return 'c';
                case '#': return 'h';
                case '\u00A3': return 'l';
                case '\u00A5': return 'y';
                // Idem CharMatchesAlias: ¦/¡/†/°/× ("m¦ra",
                // "sigh†", "×hair" persistiam; "s¦ot-medkit"
                // escapava da chave canônica e do piso).
                case '\u00A6': case '\u00A1': return 'i';
                case '\u2020': case '\u2021': return 't';
                case '\u00B0': return 'o';
                case '\u00D7': case '\u2715': case '\u2716':
                case '\u2573': case '\u2A2F': return 'x';
                // Idem colchete/chave (=c), circunflexo (=a),
                // til (=s) e barra (=i/l): "{rosshair"/"mir^"/
                // "~ight"/"m/ra" persistiam aqui.
                case '{': case '[': case '}': case ']': case '>':
                    return 'c';
                case '^': return 'a';
                case '~': return 's';
                case '/': case '\\': return 'i';
                default: return '\0';
            }
        }

        // Dígito disfarçado de letra (mapa do controlador + 6/9=g:
        // "6unsight"/"si6ht"/"9unsight" escapavam da loja);
        // '\0' p/ letra e p/ dígito sem disfarce (2/8).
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

        private static readonly string[] CrosshairWords =
        {
            "crosshair", "crosshairs",
            "reticle", "reticles",
            "reticulo", "reticulos",
            "reticula", "reticulas",
            "reticule", "reticules",
            "mira", "miras",
            "mirinha", "mirinhas",
            "aimpoint",
            "gunsight", "gunsights",
            "ironsight", "ironsights",
            "sight", "sights",
            "xhair", "xhairs",
            "aimdot", "aimdots",
            "centerdot", "centerdots",
            "centredot", "centredots",
            "graticule", "graticules",
            "graticula", "graticulas",
            "crosswire", "crosswires",
            "sightline", "sightlines",
            "mirilla", "mirillas",
            "mirino", "mirinos",
            // Idem catálogo: token inteiro só ("escopeta"/
            // "telescope"/"optical" não casam).
            "scope", "scopes", "scoped",
            "optic", "optics",
            "reddot", "reddots",
        };

        private static bool IsExactCrosshairWord(string word)
        {
            foreach (string term in CrosshairWords)
                if (EqualsAlias(word, term)) return true;
            return false;
        }

        private static bool IsCrosshairWord(string word)
        {
            if (IsExactCrosshairWord(word)) return true;
            // Mira colada sem fronteira ("miracentral"; diminutivo
            // "mirinha" troca o a por i): prefixo fora da whitelist
            // do botão é a mira. "minimap"/"minimapa" não casam.
            if (!MatchesAliasAt(word, 0, "mira") &&
                !MatchesAliasAt(word, 0, "mirinh"))
                return false;
            foreach (string allowed in MiraWhitelist)
                if (EqualsAlias(word, allowed)) return false;
            return true;
        }

        /// <summary>
        /// Id canônico do grupo/slots conhecidos p/ variante de
        /// grafia, ou o próprio id se não é um deles. Sem isto a
        /// variante gravava sob chave separada e lia sem o piso
        /// efetivo grupo×slot (ParentIdOf só conhece o id canônico):
        /// "Slot-Medkit" a 15%/60% com o grupo a 15%/60% lia 15%/60%
        /// em vez de ser elevado a 100%. Vale a MESMA leitura da
        /// mira, não só caixa/separador/acento: leet substituído
        /// ("slot-medk1t", "sl0t-medkit", "$lot-medkit",
        /// "slot-ener6y", "qu1ck-inventory"), dígito/símbolo
        /// inserido ou sufixo ("slot2medkit", "s1lot-medkit",
        /// "slot-medkit1" — só-letras revela o id), Unicode/
        /// homóglifo (NormalizeIdText, incl. μ=m em "slot-μedkit"
        /// e μ=u em "qμick-inventory") e plural ("slot-medkits").
        /// Os ids estáveis do catálogo já são canônicos e não
        /// mudam; a variante só passa a apontar p/ o mesmo
        /// elemento/chave. Id que só CONTÉM o conhecido
        /// ("slot-medkit-large") não casa: pode ser outro elemento.
        /// </summary>
        private static string CanonicalKnownId(string elementId)
        {
            if (string.IsNullOrEmpty(elementId)) return elementId;
            // Placeholder ambíguo (μ=m/u em "slot-μedkit"/
            // "qμick-inventory", 1=i/l em "s1ot-medkit", 9=g/q
            // em "9uick-inventory") decide no CharMatchesAlias,
            // como na mira — sem isto a variante gravava sob
            // chave separada e lia sem o piso efetivo.
            return CanonicalKnownIdNormalized(
                NormalizeIdText(elementId)) ?? elementId;
        }

        private static string CanonicalKnownIdNormalized(string normalized)
        {
            var aliasFlat = new StringBuilder(normalized.Length);
            var lettersFlat = new StringBuilder(normalized.Length);
            foreach (char c in normalized)
            {
                if (char.IsLetterOrDigit(c) || LeetSymbol(c) != '\0')
                    aliasFlat.Append(LowerAliasChar(c));
                if (char.IsLetter(c))
                    lettersFlat.Append(LowerAliasChar(c));
            }
            string leet = aliasFlat.ToString();
            string letters = lettersFlat.ToString();
            if (MatchesKnownFlat(leet, "quickinventory") ||
                MatchesKnownFlat(letters, "quickinventory"))
                return QuickInventoryId;
            for (int i = 0; i < QuickInventorySlotIds.Length; i++)
            {
                string flat = QuickInventorySlotIds[i].Replace("-", "");
                if (MatchesKnownFlat(leet, flat) ||
                    MatchesKnownFlat(letters, flat))
                    return QuickInventorySlotIds[i];
            }
            return null;
        }

        // Alinhamento candidato×id conhecido: cada caractere do
        // candidato ou casa a próxima letra do id por alias
        // (substituição leet/Unicode: "slot-medk1t") ou — só se
        // for dígito/símbolo — é pulado (inserido/sufixo:
        // "slot2medkit", "slot-medkit1"), e as duas leituras
        // COMBINAM no mesmo id. Comparar só as formas cheia e
        // só-letras deixava a combinação escapar da chave
        // canônica e do piso efetivo: "slot-medk1t1"/
        // "qu1ck-inventory1"/"$lot-medkit1" gravavam sob chave
        // separada e liam 15%/60% com o grupo a 15%/60%. Letra
        // nunca é pulada, então "slot-medkit-large"/"my-slot-
        // medkit" continuam outro elemento. Plural opcional no
        // fim ("slot-medkits", "slot-medkit1s"). DP sobre as
        // posições do id alcançáveis (id ≤ 14 letras; candidato
        // longo só custa linear nele).
        private static bool MatchesKnownFlat(string candidate, string flat)
        {
            // Posição flat.Length = id completo; +1 = plural lido.
            var reachable = new bool[flat.Length + 2];
            reachable[0] = true;
            foreach (char c in candidate)
            {
                var next = new bool[flat.Length + 2];
                for (int pos = 0; pos < reachable.Length; pos++)
                {
                    if (!reachable[pos]) continue;
                    if (!char.IsLetter(c)) next[pos] = true;
                    if (pos < flat.Length &&
                        CharMatchesAlias(c, flat[pos]))
                        next[pos + 1] = true;
                    else if (pos == flat.Length &&
                        CharMatchesAlias(c, 's'))
                        next[pos + 1] = true;
                }
                reachable = next;
            }
            return reachable[flat.Length] ||
                   reachable[flat.Length + 1];
        }

        // Tira os disfarces de grafia antes de tokenizar (união do
        // controlador e das alças/módulo, sem ficar atrás de
        // nenhum): largura cheia (Ｃrosshair), zero-width/
        // soft-hyphen no meio da palavra (cross\u200bhair), acento
        // combinante (mi\u0301ra), letras sem decomposição
        // (ı, ø, æ, ſ, ɑ, ɡ...), small caps (ᴍɪʀᴀ, sem
        // decomposição no FormKD), homóglifos cirílicos/gregos/
        // armênios/coptas comuns das letras dos termos da mira
        // (м=m, т=t, н=h, ѕ=s, һ=h, η=n, Η=h, υ=u em "gυnsight",
        // ϲ=c, г/я=r) e dígito de outro sistema (١ arábico,
        // १ devanágari, ① cercado: vira o dígito ASCII, p/ o
        // leet/sufixo enxergar "m١ra" como "m1ra"). Sem isto cada
        // um quebrava o token da mira em pedaços inocentes e o id
        // escapava da loja mesmo barrado no catálogo/alças.
        // Nenhum id estável usa esses caracteres, então o mapa
        // não alcança elemento legítimo.
        private static string NormalizeIdText(string text)
        {
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char raw = text[i];
                // Astral (par de surrogates): letra matemática
                // (𝐦𝐢𝐫𝐚), dígito matemático (𝟏 em "m𝟏ra"),
                // cercada/quadrada (🄼🄸🅁🄰) e indicador
                // regional (🇲🇮🇷🇦) viram ASCII aqui — o FormKD nem
                // sempre decompõe fora do BMP (Mono não decompõe), e
                // cada surrogate solto quebrava o token em pedaços.
                if (char.IsHighSurrogate(raw) &&
                    i + 1 < text.Length &&
                    char.IsLowSurrogate(text[i + 1]))
                {
                    int codePoint = char.ConvertToUtf32(raw, text[i + 1]);
                    // Tag ASCII (U+E0020–U+E007E: "mi" + tag-r +
                    // "a", mira inteira em tags): é o próprio
                    // caractere ASCII disfarçado, inclusive
                    // dígito/símbolo leet em tag.
                    if (codePoint >= 0xE0020 && codePoint <= 0xE007E)
                    {
                        sb.Append((char)(codePoint - 0xE0000));
                        i++;
                        continue;
                    }
                    char astral = AstralLetter(codePoint);
                    if (astral != '\0')
                    {
                        sb.Append(astral);
                        i++;
                        continue;
                    }
                    // Formato/marca astral (seletor de variação
                    // U+E0100+, language tag, cancel tag): some,
                    // como o zero-width do BMP — o par de
                    // surrogates cru quebrava o token e entrava
                    // no texto plano como dois separadores.
                    UnicodeCategory astralCategory =
                        CharUnicodeInfo.GetUnicodeCategory(text, i);
                    if (astralCategory == UnicodeCategory.Format ||
                        astralCategory ==
                            UnicodeCategory.NonSpacingMark ||
                        astralCategory ==
                            UnicodeCategory.EnclosingMark)
                    {
                        i++;
                        continue;
                    }
                }
                AppendNormalizedChar(sb, raw);
            }
            // FormKD: desfaz compatibilidade do BMP (cercadas e
            // ligaduras viram ASCII; o astral já saiu em
            // AstralLetter) E decompõe acento composto ("MÍRA" ->
            // "MI" + acento combinante, removido abaixo) — FormKC
            // sozinho mantinha o "Í" composto e "MÍRA" escapava do
            // token "mira".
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
                // Segunda passada do mapa (como nas alças/módulo):
                // o FormKD decompõe o homóglifo pré-composto com
                // acento ("mїra" -> "mіra", "άimpoint" ->
                // "αimpoint", "mίra" -> "mιra") DEPOIS da primeira
                // passada; sem remapear aqui, a letra cirílica/
                // grega decomposta escapava de todas as comparações
                // e o id persistia na loja.
                AppendNormalizedChar(clean, c);
            }
            return clean.ToString();
        }

        /// <summary>
        /// Um caractere sem disfarce: largura cheia vira ASCII,
        /// formato (zero-width/soft-hyphen) some, dígito decimal de
        /// qualquer sistema vira o dígito ASCII e homóglifo visual
        /// (cirílico/grego/armênio/copta, small caps, IPA, letra
        /// sem decomposição) vira a letra latina que ele imita.
        /// Roda antes E depois do FormKD (ver NormalizeIdText).
        /// Tabela união módulo/controlador/alças (cherokee,
        /// lisu, armênio, IPA, small caps, modificadora,
        /// subscrita, ligadura IJ...) + os que só a loja tinha
        /// (հ/օ/ա e maiúsculas, к=k, п=n, numeral romano,
        /// µ/ª/º/ℓ/℮). Homóglifo AMBÍGUO não vira letra aqui:
        /// sai como placeholder canônico (μ, υ, р, с, х, н, Η,
        /// ν, и, г, л, γ, σ, ω, ո, ս, մ, ɣ) e quem decide a
        /// leitura é o CharMatchesAlias — escolher uma só
        /// deixava a outra grafia persistir ("miрa" com р=r
        /// virava "mipa"). Id legítimo do catálogo é ASCII
        /// simples, então
        /// mapear a mais nunca alcança um controle de verdade — e
        /// o botão de mirar continua passando porque "mirar"
        /// normalizado cai na whitelist, venha ele em qualquer
        /// grafia.
        /// </summary>
        private static void AppendNormalizedChar(StringBuilder sb, char c)
        {
            // Filler invisível de categoria LETRA (Hangul filler
            // U+115F/U+1160/U+3164/U+FFA0, braille em branco
            // U+2800): não é Format nem marca combinante, então
            // entrava no texto plano/só-letras e quebrava o termo
            // ("mi\u3164ra" persistia; "slot-me\u3164dkit" escapava
            // da chave canônica e do piso efetivo). Some, como o
            // zero-width.
            if (c == '\u115F' || c == '\u1160' || c == '\u3164' ||
                c == '\uFFA0' || c == '\u2800')
                return;
            if (c >= '\uFF01' && c <= '\uFF5E')
                c = (char)(c - 0xFEE0);
            UnicodeCategory category =
                CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.Format)
                return;
            // Dígito decimal de outro sistema (١٢٣, १२३, ๑๒๓...):
            // o valor é o mesmo dígito ASCII p/ leet/sufixo.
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
            // Letra cercada/parentesada do BMP (ⓜⓘⓡⓐ, ⒨⒤⒭⒜):
            // idem dígito cercado — não depender do FormKD do Mono.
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
            // Dígito sobrescrito/subscrito/parentesado/pontuado/
            // duplo-cercado (¹₁⑴⒈⓵⓿): o FormKD do Mono decompõe
            // ¹₁, mas ⑴ vira "(1)" — o "(" injetado é símbolo
            // leet (=c) e "m⑴ra" escapava — e ⓵/⓿ não decompõe
            // (vira separador). Mapear à mão, como o cercado,
            // p/ a leitura não depender do runtime.
            if (c == '\u2070' || c == '\u2080' || c == '\u24FF')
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
            if (c >= '\u24F5' && c <= '\u24FE')
            {
                sb.Append((char)('1' + (c - '\u24F5')));
                return;
            }
            // Símbolo de letra (℮/ℯ=e, ℴ=o, ℊ=g): idem, sem
            // depender de o FormKD decompor ("r℮ticle",
            // "ℊunsight" são a mira).
            if (c == '\u212E' || c == '\u212F')
            {
                sb.Append('e');
                return;
            }
            if (c == '\u2134')
            {
                sb.Append('o');
                return;
            }
            if (c == '\u210A')
            {
                sb.Append('g');
                return;
            }
            // Letra modificadora/sobrescrita (ᵐⁱʳᵃ), letra com
            // traço (ħ/ŋ/ŧ), ɯ/ɰ e numeral romano (ⅿira): o
            // FormKD decompõe alguns em alguns runtimes; mapear à
            // mão p/ não depender dele, como o dígito cercado.
            switch (c)
            {
                case '\u1D43': sb.Append('a'); return;
                case '\u1D9C': case '\u216D': case '\u217D':
                    sb.Append('c'); return;
                case '\u216E': case '\u217E': sb.Append('d'); return;
                case '\u1D49': sb.Append('e'); return;
                case '\u1D4D': sb.Append('g'); return;
                case '\u0127': case '\u0126': case '\u02B0':
                    sb.Append('h'); return;
                case '\u2071': case '\u2160': case '\u2170':
                    sb.Append('i'); return;
                case '\u02E1': case '\u216C': case '\u217C':
                    sb.Append('l'); return;
                case '\u1D50': case '\u026F': case '\u0270':
                case '\u216F': case '\u217F':
                    sb.Append('m'); return;
                case '\u014B': case '\u014A': case '\u207F':
                    sb.Append('n'); return;
                case '\u1D52': sb.Append('o'); return;
                case '\u1D56': sb.Append('p'); return;
                case '\u02B3': sb.Append('r'); return;
                case '\u02E2': sb.Append('s'); return;
                case '\u0167': case '\u0166': case '\u1D57':
                    sb.Append('t'); return;
                case '\u1D58': sb.Append('u'); return;
                case '\u2164': case '\u2174': sb.Append('v'); return;
                case '\u02B7': sb.Append('w'); return;
                case '\u2169': case '\u2179': sb.Append('x'); return;
                case '\u02B8': sb.Append('y'); return;
            }
            // Rúnico, braille e glagolítico (alfabetos inteiros
            // sem decomposição): "ᛗᛁᚱᚨ"/"⠍⠊⠗⠁"/"ⰿⰻⱃⰰ"
            // (mira) e "ᛋᛁᚷᚺᛏ" (sight) persistiam — cada
            // caractere é letra p/ o token, mas nenhuma tabela
            // os lia. Moeda que faltava no bloco 20A0-20BF
            // (₠/₰/₼ já tinha/сом) idem, sem depender do
            // FormKD do runtime.
            switch (c)
            {
                case '\u20A0': case '\u20C0':
                    sb.Append('c'); return;
                case '\u20B0': sb.Append('p'); return;
                // Rúnico
                case '\u16A8': case '\u16A9': case '\u16AA':
                    sb.Append('a'); return;
                case '\u16D2': sb.Append('b'); return;
                case '\u16B2': sb.Append('c'); return;
                case '\u16DE': sb.Append('d'); return;
                case '\u16D6': sb.Append('e'); return;
                case '\u16A0': case '\u16A1': sb.Append('f'); return;
                case '\u16B7': sb.Append('g'); return;
                case '\u16BA': case '\u16BB': sb.Append('h'); return;
                case '\u16C1': sb.Append('i'); return;
                case '\u16C3': sb.Append('j'); return;
                case '\u16DA': sb.Append('l'); return;
                case '\u16D7': sb.Append('m'); return;
                case '\u16BE': case '\u16BF': sb.Append('n'); return;
                case '\u16DF': sb.Append('o'); return;
                case '\u16C8': sb.Append('p'); return;
                case '\u16B1': sb.Append('r'); return;
                case '\u16CB': case '\u16CA': case '\u16CC':
                    sb.Append('s'); return;
                case '\u16CF': case '\u16D0': sb.Append('t'); return;
                case '\u16A2': case '\u16A3': sb.Append('u'); return;
                case '\u16B9': sb.Append('w'); return;
                case '\u16C9': sb.Append('z'); return;
                // Braille (padrões de letra a-z)
                case '\u2801': sb.Append('a'); return;
                case '\u2803': sb.Append('b'); return;
                case '\u2809': sb.Append('c'); return;
                case '\u2819': sb.Append('d'); return;
                case '\u2811': sb.Append('e'); return;
                case '\u280B': sb.Append('f'); return;
                case '\u281B': sb.Append('g'); return;
                case '\u2813': sb.Append('h'); return;
                case '\u280A': sb.Append('i'); return;
                case '\u281A': sb.Append('j'); return;
                case '\u2805': sb.Append('k'); return;
                case '\u2807': sb.Append('l'); return;
                case '\u280D': sb.Append('m'); return;
                case '\u281D': sb.Append('n'); return;
                case '\u2815': sb.Append('o'); return;
                case '\u280F': sb.Append('p'); return;
                case '\u281F': sb.Append('q'); return;
                case '\u2817': sb.Append('r'); return;
                case '\u280E': sb.Append('s'); return;
                case '\u281E': sb.Append('t'); return;
                case '\u2825': sb.Append('u'); return;
                case '\u2827': sb.Append('v'); return;
                case '\u283A': sb.Append('w'); return;
                case '\u282D': sb.Append('x'); return;
                case '\u283D': sb.Append('y'); return;
                case '\u2835': sb.Append('z'); return;
            }
            // Glagolítico (maiúsculas 2C00+, minúsculas 2C30+,
            // mesma ordem): só as letras com leitura latina.
            if ((c >= '\u2C00' && c <= '\u2C2F') ||
                (c >= '\u2C30' && c <= '\u2C5F'))
            {
                const string glagolitic =
                    "abvgde\0\0ziii\0klmnoprstufh";
                int offset = c >= '\u2C30' ? c - '\u2C30' : c - '\u2C00';
                if (offset < glagolitic.Length &&
                    glagolitic[offset] != '\0')
                {
                    sb.Append(glagolitic[offset]);
                    return;
                }
            }
            // Varredura por nome Unicode (LATIN ... LETTER X,
            // small capital/modifier/subscript/combining) contra
            // os termos da mira e os ids conhecidos: estas eram
            // as que escapavam da tabela abaixo (ₙ subscrito em
            // "guₙsight"/"quick-iₙventory" furava mira E piso,
            // ꞯ small-capital q em "ꞯuick-inventory", letra
            // combinante 0363–036E/1DD7+ que a remoção de marca
            // apagava, Latin Extended-D/A7xx/ABxx com traço/
            // gancho sem decomposição) + letterlike/moeda/
            // símbolo matemático de forma de letra que faltava
            // (ℇ/ⅇ/∃/∈=e, ℘/₧=p, ℞/℟/₨=r, ℣/∨=v, K já tinha,
            // ₣/ⅎ=f, ₪=s, ₴=h, ₾=l, ∀=a, ∏/∩=n, ∪=u, ⊂=c,
            // ⊤/⊥=t, ∂=d). Nenhum id estável usa estes
            // caracteres.
            switch (c)
            {
                case '\u023A': case '\u0363': case '\u1D8F': case '\u1DF2': case '\u2200': case '\u2C65':
                case '\uAB31':
                    sb.Append('a'); return;
                case '\u0187': case '\u023B': case '\u023C': case '\u0255': case '\u0368': case '\u1DD7':
                case '\u2282': case '\uA792': case '\uA793': case '\uA794': case '\uA7C4':
                    sb.Append('c'); return;
                case '\u018A': case '\u018B': case '\u018C': case '\u0221': case '\u0256': case '\u0257':
                case '\u0369': case '\u1D6D': case '\u1D81': case '\u1D91': case '\u20AF': case '\u2145':
                case '\u2146': case '\u2202': case '\uA7C7': case '\uA7C8':
                    sb.Append('d'); return;
                case '\u0246': case '\u0247': case '\u0364': case '\u1D92': case '\u2107': case '\u2147':
                case '\u2203': case '\u2208': case '\u2C78': case '\uAB32': case '\uAB34':
                    sb.Append('e'); return;
                case '\u20A3': case '\u214E':
                    sb.Append('f'); return;
                case '\u01E4': case '\u01E5': case '\u029B': case '\u1D83': case '\u1DDA': case '\u1DDB':
                case '\u2141': case '\uA7A0': case '\uA7A1':
                    sb.Append('g'); return;
                case '\u036A': case '\u20B4': case '\u2C67': case '\u2C68': case '\uA795': case '\uA7AA':
                    sb.Append('h'); return;
                case '\u0365': case '\u1D96': case '\u2148': case '\uA7AE': case '\uA7FE':
                    sb.Append('i'); return;
                case '\u2149':
                    sb.Append('j'); return;
                case '\u0198': case '\u0199': case '\u1D84': case '\u1DDC': case '\u2C69': case '\u2C6A':
                case '\uA740': case '\uA741': case '\uA742': case '\uA743': case '\uA744': case '\uA745':
                case '\uA7A2': case '\uA7A3':
                    sb.Append('k'); return;
                case '\u0234': case '\u023D': case '\u026B': case '\u026C': case '\u1D85': case '\u1DDD':
                case '\u1DDE': case '\u1DEC': case '\u20BE': case '\u2142': case '\u2143': case '\u2C60':
                case '\u2C61': case '\u2C62': case '\uA748': case '\uA749': case '\uA78E': case '\uA7AD':
                case '\uAB37': case '\uAB38': case '\uAB39':
                    sb.Append('l'); return;
                case '\u036B': case '\u1D6F': case '\u1D86': case '\u1DDF': case '\uAB3A':
                    sb.Append('m'); return;
                case '\u0149': case '\u0220': case '\u0235': case '\u1D70': case '\u1D87': case '\u1DE0':
                case '\u1DE1': case '\u2099': case '\u220F': case '\u2229': case '\uA790': case '\uA791':
                case '\uA7A4': case '\uA7A5': case '\uAB3B':
                    sb.Append('n'); return;
                case '\u0366': case '\u1DED': case '\u1DF3': case '\u2C7A': case '\uA74A': case '\uA74B':
                case '\uA74C': case '\uA74D': case '\uAB3D': case '\uAB3E':
                    sb.Append('o'); return;
                case '\u01A4': case '\u01A5': case '\u1D71': case '\u1D88': case '\u1DEE': case '\u20A7':
                case '\u2118': case '\u2C63': case '\uA750': case '\uA751': case '\uA752': case '\uA753':
                case '\uA754': case '\uA755':
                    sb.Append('p'); return;
                case '\u024A': case '\u024B': case '\u02A0': case '\u213A': case '\uA756': case '\uA757':
                case '\uA758': case '\uA759': case '\uA7AF':
                    sb.Append('q'); return;
                case '\u024C': case '\u024D': case '\u036C': case '\u1D72': case '\u1D73': case '\u1D89':
                case '\u1DCA': case '\u1DE2': case '\u1DE3': case '\u20A8': case '\u211E': case '\u211F':
                case '\u2C64': case '\uA75A': case '\uA75B': case '\uA7A6': case '\uA7A7': case '\uAB46':
                case '\uAB47': case '\uAB49':
                    sb.Append('r'); return;
                case '\u023F': case '\u1D74': case '\u1D8A': case '\u1DE4': case '\u20AA': case '\u2C7E':
                case '\uA7A8': case '\uA7A9': case '\uA7C5': case '\uA7C9': case '\uA7CA':
                    sb.Append('s'); return;
                case '\u01AB': case '\u0236': case '\u023E': case '\u036D': case '\u1D75': case '\u22A4':
                case '\u22A5': case '\u2C66':
                    sb.Append('t'); return;
                case '\u0244': case '\u0367': case '\u1D99': case '\u1DF0': case '\u1DF4': case '\u222A':
                case '\uA7B8': case '\uA7B9': case '\uAB4E': case '\uAB4F': case '\uAB52':
                    sb.Append('u'); return;
                case '\u01B2': case '\u036E': case '\u1D8C': case '\u2123': case '\u2228': case '\u2C71':
                case '\u2C74': case '\uA75E': case '\uA75F':
                    sb.Append('v'); return;
                case '\u01B3': case '\u01B4': case '\u024E': case '\u024F': case '\u1EFE': case '\u1EFF':
                case '\u2144': case '\uAB5A':
                    sb.Append('y'); return;
                case '\u1D5B': sb.Append('v'); return;
                case '\u03A8': case '\u03C8': sb.Append('y'); return;
                case '\u039B': sb.Append('a'); return;
                case '\u039E': case '\u03BE': sb.Append('e'); return;
                case '\u03A6': case '\u03C6':
                case '\u0424': case '\u0444':
                    sb.Append('\u03C6'); return;
                case '\u0417': case '\u0437': sb.Append('3'); return;
                case '\u0427': case '\u0447': sb.Append('4'); return;
                case '\u042C': case '\u044C': sb.Append('b'); return;
                case '\u1D5D': case '\u1D66': sb.Append('b'); return;
                case '\u1D5E': case '\u1D67':
                    sb.Append('\u0263'); return;
                case '\u1D5F': sb.Append('d'); return;
                case '\u1D60': case '\u1D69':
                    sb.Append('\u03C6'); return;
                case '\u1D61': case '\u1D6A':
                    sb.Append('\u0445'); return;
                case '\u1D68': sb.Append('\u0440'); return;
                case '\u1D2E': sb.Append('b'); return;
                case '\u1D34': sb.Append('h'); return;
                case '\u1D3A': sb.Append('n'); return;
                case '\u1DA0': sb.Append('f'); return;
                case '\u2C7D': sb.Append('v'); return;
                case '\uA7F2': sb.Append('c'); return;
                case '\uA7F3': sb.Append('f'); return;
                case '\uA7F4': sb.Append('q'); return;
                case '\u2211': sb.Append('\u03C3'); return;
                case '\u2227': case '\u02C6': sb.Append('^'); return;
                case '\u02DC': sb.Append('~'); return;
            }
            switch (c)
            {
                case '\u00AA': case '\u0250': case '\u0251':
                case '\u0391': case '\u03B1': case '\u0410':
                case '\u0430': case '\u0531': case '\u0561':
                case '\u13AA': case '\u1D00': case '\u1D2C':
                case '\u2090': case '\u2C6D': case '\u2C6F':
                case '\u2C70': case '\u2C80': case '\u2C81':
                case '\u20B3': case '\u212B':
                    sb.Append('a'); break;
                case '\u0299': case '\u0392': case '\u03B2':
                case '\u20BF': case '\u212C':
                case '\u0412': case '\u0432': case '\u13CF':
                case '\u1D03': case '\u1D47':
                    sb.Append('b'); break;
                case '\u0186': case '\u0188': case '\u13DF':
                case '\u00A9': case '\u03FD': case '\u03FE':
                case '\u03FF': case '\u03F6': case '\u0551':
                case '\u20A1': case '\u20A2': case '\u20B5':
                case '\u2102': case '\u212D':
                case '\u1D04': case '\u2183': case '\u2184':
                case '\u2CA4': case '\u2CA5': case '\uA4DA':
                    sb.Append('c'); break;
                case '\u00D0': case '\u00F0': case '\u0110':
                case '\u20AB':
                case '\u0111': case '\u0394': case '\u03B4':
                case '\u0414': case '\u0434': case '\u13A0':
                case '\u1D05': case '\u1D06': case '\u1D30':
                case '\u1D48':
                    sb.Append('d'); break;
                case '\u0190': case '\u01DD': case '\u0258':
                case '\u0535': case '\u0537': case '\u2130':
                case '\u0259': case '\u025A': case '\u025B':
                case '\u025C': case '\u029A': case '\u0395':
                case '\u03B5': case '\u03F5': case '\u0404':
                case '\u0415': case '\u042D': case '\u0435':
                case '\u044D': case '\u0454': case '\u0565':
                case '\u0567': case '\u13AC': case '\u1D07':
                case '\u1D08': case '\u1D31': case '\u2091':
                case '\u212E': case '\u2C7B': case '\u2C88':
                case '\u2C89':
                    sb.Append('e'); break;
                case '\u0192': case '\u1D4A': case '\uA730':
                case '\u0556': case '\u0586': case '\u2131':
                    sb.Append('f'); break;
                case '\u0193': case '\u0260': case '\u0261':
                case '\u20B2':
                case '\u0262': case '\u0581': case '\u13A6':
                case '\u1D33': case '\uA4D6':
                    sb.Append('g'); break;
                case '\u0266': case '\u029C': case '\u04BA':
                case '\u210B': case '\u210C': case '\u210D':
                case '\u210E': case '\u2C8E': case '\u2C8F':
                case '\u04BB': case '\u0540': case '\u0570':
                case '\u13BB': case '\u2095': case '\uA4E6':
                    sb.Append('h'); break;
                case '\u0131': case '\u0196': case '\u0197':
                case '\u053B': case '\u2110': case '\u2111':
                case '\u2129': case '\u2139':
                case '\u0268': case '\u0269': case '\u026A':
                case '\u0399': case '\u03B9': case '\u0406':
                case '\u0407': case '\u0456': case '\u0457':
                case '\u04C0': case '\u04CF': case '\u056B':
                case '\u13A5': case '\u1D09': case '\u1D35':
                case '\u1D62': case '\u1D7B': case '\u2C92':
                case '\u2C93': case '\uA4F2':
                    sb.Append('i'); break;
                case '\u02B2': case '\u03F3': case '\u0408':
                case '\u0458': case '\u13D9': case '\u1D0A':
                case '\u1D36': case '\u1D7C': case '\u2C7C':
                    sb.Append('j'); break;
                case '\u039A': case '\u03BA': case '\u041A':
                case '\u20AD': case '\u212A':
                case '\u043A': case '\u056F': case '\u13E6':
                case '\u1D0B': case '\u1D37': case '\u1D4F':
                case '\u2096': case '\u2C94': case '\u2C95':
                    sb.Append('k'); break;
                case '\u0141': case '\u0142': case '\u019A':
                case '\u053C': case '\u20A4': case '\u20B6':
                case '\u2112': case '\u2C96': case '\u2C97':
                case '\u026D': case '\u029F': case '\u03BB':
                case '\u056C': case '\u13DE': case '\u1D0C':
                case '\u1D38': case '\u2097': case '\u2113':
                case '\uA4E1':
                    sb.Append('l'); break;
                case '\u0271': case '\u039C': case '\u041C':
                case '\u03FA': case '\u03FB': case '\u20A5':
                case '\u20BC': case '\u2133':
                case '\u043C': case '\u13B7': case '\u1D0D':
                case '\u1D39': case '\u2098': case '\u2C6E':
                case '\u2C98': case '\u2C99': case '\uA4DF':
                    sb.Append('m'); break;
                case '\u019D': case '\u019E': case '\u0272':
                case '\u0546': case '\u0576': case '\u20A6':
                case '\u2115':
                case '\u0273': case '\u0274': case '\u03A0':
                case '\u03B7': case '\u03C0': case '\u041F':
                case '\u043F': case '\u13C1': case '\u1D0E':
                case '\u1D28': case '\u1D2B': case '\u2C9A':
                case '\u2C9B': case '\uA4E0':
                    sb.Append('n'); break;
                case '\u00BA': case '\u00D8': case '\u00F8':
                case '\u03F4':
                case '\u019F': case '\u0254': case '\u0275':
                case '\u0398': case '\u039F': case '\u03B8':
                case '\u03BF': case '\u041E': case '\u043E':
                case '\u0555': case '\u0585': case '\u13A3':
                case '\u1D0F': case '\u1D10': case '\u1D3C':
                case '\u2092': case '\u2126': case '\u2C9E':
                case '\u2C9F': case '\uA4F3':
                    sb.Append('o'); break;
                case '\u00DE': case '\u00FE': case '\u057A':
                case '\u03FC': case '\u054A': case '\u0553':
                case '\u20B1': case '\u2117': case '\u2119':
                case '\u0584': case '\u13E2': case '\u1D18':
                case '\u1D29': case '\u1D3E': case '\u1D7D':
                case '\u209A': case '\u2CA2': case '\u2CA3':
                case '\uA4D1':
                    sb.Append('p'); break;
                case '\u03D8': case '\u03D9': case '\u211A':
                    sb.Append('q'); break;
                case '\u01A6': case '\u0279':
                case '\u00AE': case '\u054C': case '\u0550':
                case '\u057C': case '\u20B9': case '\u20BD':
                case '\u211B': case '\u211C': case '\u211D':
                case '\u027C': case '\u027D': case '\u027E':
                case '\u0280': case '\u0281': case '\u042F':
                case '\u044F': case '\u0580': case '\u13A1':
                case '\u1D19': case '\u1D1A': case '\u1D26':
                case '\u1D3F': case '\u1D63':
                    sb.Append('r'); break;
                case '\u017F': case '\u01A7': case '\u01A8':
                case '\u20B7':
                case '\u01A9': case '\u0282': case '\u0283':
                case '\u0405': case '\u0455': case '\u13CD':
                case '\u209B': case '\uA4E2': case '\uA731':
                    sb.Append('s'); break;
                case '\u01AC': case '\u01AD': case '\u01AE':
                case '\u054F': case '\u20AE': case '\u20B8':
                case '\u20BA':
                case '\u0287': case '\u0288': case '\u03A4':
                case '\u03C4': case '\u0422': case '\u0442':
                case '\u057F': case '\u13A2': case '\u1D1B':
                case '\u1D40': case '\u209C': case '\u2CA6':
                case '\u2CA7': case '\uA4D4':
                    sb.Append('t'); break;
                case '\u01B1': case '\u0289': case '\u028A':
                case '\u13ED': case '\u1D1C': case '\u1D1D':
                case '\u1D41': case '\u1D64': case '\u1D7E':
                    sb.Append('u'); break;
                case '\u028B': case '\u028C': case '\u057E':
                case '\u054E':
                case '\u13E4': case '\u1D20': case '\u1D65':
                    sb.Append('v'); break;
                case '\u0428': case '\u0429': case '\u0448':
                case '\u0552': case '\u20A9':
                case '\u0449': case '\u0582': case '\u13B3':
                case '\u1D21': case '\u1D42':
                    sb.Append('w'); break;
                case '\u02E3': case '\u2093': case '\u2CAC':
                case '\u2CAD':
                    sb.Append('x'); break;
                case '\u028F': case '\u0575': case '\u13EF':
                case '\u1D7F': case '\u2CA8': case '\u2CA9':
                    sb.Append('y'); break;
                case '\u0292': case '\u0396': case '\u03B6':
                case '\u0536': case '\u2124': case '\u2128':
                case '\u13C3': case '\u1D22': case '\u1DBB':
                    sb.Append('z'); break;
                case '\u00C6': case '\u00E6': case '\u1D01':
                    sb.Append("ae"); break;
                case '\u0152': case '\u0153': case '\u0276':
                    sb.Append("oe"); break;
                case '\u00DF':
                    sb.Append("ss"); break;
                case '\u0132': case '\u0133':
                    sb.Append("ij"); break;
                case '\u00B5': case '\u03BC':
                    sb.Append('\u03BC'); break;
                case '\u03A5': case '\u03C5': case '\u03D2':
                case '\u0423': case '\u0443':
                    sb.Append('\u03C5'); break;
                case '\u03A1': case '\u03C1': case '\u03F1':
                case '\u0420': case '\u0440':
                    sb.Append('\u0440'); break;
                case '\u03C2': case '\u03F2': case '\u03F9':
                case '\u0421': case '\u0441':
                    sb.Append('\u0441'); break;
                case '\u03A7': case '\u03C7': case '\u0425':
                case '\u0445':
                    sb.Append('\u0445'); break;
                case '\u041D': case '\u043D':
                    sb.Append('\u043D'); break;
                case '\u0397':
                    sb.Append('\u0397'); break;
                case '\u039D': case '\u03BD':
                    sb.Append('\u03BD'); break;
                case '\u0418': case '\u0438':
                    sb.Append('\u0438'); break;
                case '\u0413': case '\u0433':
                    sb.Append('\u0433'); break;
                case '\u041B': case '\u043B':
                    sb.Append('\u043B'); break;
                case '\u0393': case '\u03B3':
                    sb.Append('\u03B3'); break;
                case '\u03A3': case '\u03C3':
                    sb.Append('\u03C3'); break;
                case '\u03A9': case '\u03C9':
                    sb.Append('\u03C9'); break;
                case '\u0548': case '\u0578':
                    sb.Append('\u0578'); break;
                case '\u054D': case '\u057D':
                    sb.Append('\u057D'); break;
                case '\u0544': case '\u0574':
                    sb.Append('\u0574'); break;
                case '\u0263':
                    sb.Append('\u0263'); break;
                default:
                    // Modificadora sem forma de letra mapeada
                    // (ˈ/ˋ/ʼ/ˠ/ˤ/barra de tom...): é filler —
                    // categoria LETRA fazia "miˈra"/"miʼra"
                    // entrarem no texto plano e quebrarem o
                    // termo, ao contrário do separador ASCII.
                    // Some, como o zero-width. As de forma de
                    // letra estão todas mapeadas acima.
                    if (category == UnicodeCategory.ModifierLetter)
                        return;
                    sb.Append(c); break;
            }
        }

        // Letra/dígito ASCII de um code point astral disfarçado,
        // ou '\0': blocos matemáticos (cada estilo são 52 letras
        // A-Z/a-z em sequência e 10 dígitos; os buracos reservados
        // dos símbolos ℂ/ℯ etc. caem numa letra vizinha qualquer,
        // nunca num id legítimo), cercadas/quadradas maiúsculas e
        // indicadores regionais.
        private static char AstralLetter(int codePoint)
        {
            if (codePoint >= 0x1D7CE && codePoint <= 0x1D7FF)
                return (char)('0' + (codePoint - 0x1D7CE) % 10);
            int[] mathBlocks =
            {
                0x1D400, 0x1D434, 0x1D468, 0x1D49C, 0x1D4D0, 0x1D504,
                0x1D538, 0x1D56C, 0x1D5A0, 0x1D5D4, 0x1D608, 0x1D63C,
                0x1D670,
            };
            foreach (int start in mathBlocks)
            {
                int offset = codePoint - start;
                if (offset >= 0 && offset < 26)
                    return (char)('A' + offset);
                if (offset >= 26 && offset < 52)
                    return (char)('a' + offset - 26);
            }
            int[] enclosedBlocks =
                { 0x1F130, 0x1F150, 0x1F170, 0x1F1E6 };
            foreach (int start in enclosedBlocks)
            {
                int offset = codePoint - start;
                if (offset >= 0 && offset < 26)
                    return (char)('A' + offset);
            }
            // Parentesada astral (🄐–🄩, U+1F110–U+1F129): o
            // bloco que faltava — 🄨🄩🄬🄰 persistia (a do BMP,
            // ⒨⒤⒭⒜, já era mapeada). Idem as avulsas de
            // uma letra só e as latinas astrais (Latin
            // Extended-F/G) que a varredura por nome achou.
            if (codePoint >= 0x1F110 && codePoint <= 0x1F129)
                return (char)('A' + (codePoint - 0x1F110));
            switch (codePoint)
            {
                case 0x1F12A: return 'S';
                case 0x1F12B: return 'C';
                case 0x1F12C: return 'R';
                case 0x1F18A: return 'P';
                case 0x1F1A5: return 'd';
                case 0x1DF04: case 0x1DF11: case 0x1DF13:
                case 0x1DF26: return 'l';
                case 0x1DF09: case 0x1DF2A: return 't';
                case 0x1DF16: case 0x1DF28: return 'r';
                case 0x1DF1A: return 'i';
                case 0x1DF1B: return 'o';
                case 0x1DF1D: return 'c';
                case 0x1DF1E: case 0x1DF29: return 's';
                case 0x1DF25: return 'd';
                default: return '\0';
            }
        }

        /// <summary>
        /// Grava o layout LÓGICO do elemento (sem forçar PlayerPrefs.Save;
        /// chame <see cref="Save"/> ao fechar a tela). Layout padrão apaga
        /// as chaves, para "restaurar" não deixar resíduo.
        /// O piso efetivo grupo×slot NÃO é aplicado aqui: filho de grupo é
        /// gravado exatamente como o jogador definiu (só o piso individual
        /// de <see cref="Sanitize(HudElementLayout)"/> vale), mesmo que o
        /// produto com o grupo atual fique abaixo do piso — a elevação
        /// acontece na leitura (<see cref="Get"/>), sem destruir o valor
        /// salvo. Gravar o grupo tampouco regrava os slots; só avisa via
        /// <see cref="Changed"/> que o efetivo deles mudou.
        /// A mira nunca é gravada (fora do catálogo): a chamada
        /// só apaga um eventual resíduo legado desse id.
        /// </summary>
        public static void Set(string elementId, HudElementLayout layout)
        {
            if (string.IsNullOrEmpty(elementId)) return;
            if (IsBlankId(elementId))
            {
                DeleteBlankVariants(elementId);
                return;
            }
            if (IsCrosshairId(elementId))
            {
                // Nada é gravado nem avisado: a mira não tem layout
                // p/ aplicar; só sai o resíduo legado (ver
                // DeleteCrosshairLayout).
                DeleteCrosshairLayout(elementId);
                return;
            }
            // Variante de grafia do grupo/slot grava na chave
            // canônica (e avisa Changed com o id canônico): chave
            // separada lia sem o piso efetivo e duplicava o layout.
            // Resíduo legado sob a variante recebida (gravado antes
            // desta regra, ex. "slot-medk1t") sai junto, senão
            // sobreviveria órfão nas PlayerPrefs p/ sempre.
            string canonicalId = CanonicalKnownId(elementId);
            string receivedId = elementId;
            elementId = canonicalId;
            // Resíduo determinístico do grupo/slot ("SLOT-MEDKIT",
            // "slot_medkit", "SlotMedkit", "slot-medkit1") também
            // sai na gravação: nunca é lido (a leitura é canônica),
            // mas sobrevivia órfão nas PlayerPrefs p/ sempre. A
            // família da grafia recebida idem ("slot-medk1t"
            // apaga "slot-medk1t1"/"Slot-Medk1t"). A chave
            // canônica é regravada logo abaixo (ou apagada, se o
            // layout for o padrão).
            if (IsKnownId(elementId))
            {
                var done = new HashSet<string>();
                DeleteReceivedVariants(receivedId, done);
                DeleteDeterministicVariants(elementId, done);
            }
            layout = Sanitize(layout);
            string key = KeyPrefix + elementId;
            if (layout.IsDefault)
            {
                DeleteSaved(elementId);
                ConfirmedAbsentIds.Add(elementId);
            }
            else
            {
                PlayerPrefs.SetFloat(key + ".x", layout.Offset.x);
                PlayerPrefs.SetFloat(key + ".y", layout.Offset.y);
                PlayerPrefs.SetFloat(key + ".s", layout.Scale);
                PlayerPrefs.SetFloat(key + ".a", layout.Alpha);
                // Gravou: o memo de ausência não vale mais p/ este
                // id (purga/reset posterior tem que apagar de
                // verdade, não confiar na confirmação antiga).
                ConfirmedAbsentIds.Remove(elementId);
            }
            Changed?.Invoke(elementId);
            // Grupo gravado/removido: o valor SALVO dos slots não é
            // tocado (nada de regravar elevado), mas o EFETIVO deles
            // acabou de mudar — avisa p/ quem aplica reler com Get.
            // Filho não é grupo, então não há cascata além deste nível.
            string[] childIds = ChildIdsOf(elementId);
            for (int i = 0; i < childIds.Length; i++)
                Changed?.Invoke(childIds[i]);
        }

        // Apaga o resíduo legado da mira p/ a grafia recebida e
        // devolve se alguma chave existia. Apaga o id canônico do
        // alias legado (se houver) e a variante recebida
        // ("Crosshair", " reticle ", "MÍRA"): senão um resíduo
        // gravado com outra caixa/espaços/alias sobreviveria à
        // purga (nunca lido, mas nunca apagado). Família da grafia
        // recebida também ("guns1ght" apaga "gunsight", "si-ght"
        // apaga "sight"): só o exato/sem-espaços deixava o resíduo
        // da forma base p/ sempre. E TODOS os aliases conhecidos,
        // como a purga da construção: a família da grafia recebida
        // decodifica o disfarce ambíguo pela leitura principal e
        // não alcança a forma base quando a leitura certa é a
        // outra ("miрa" р=r decodifica "mipa", "сight" с=s ->
        // "cight", "gμnsight" μ=u -> "gmnsight", "retic1e" 1=l ->
        // "reticie") nem quando o disfarce é só inserido
        // ("mi1ra", "si-!-ght", "cross2hair"): o resíduo
        // "mira"/"sight"/"gunsight"/"reticle"/"crosshair"
        // sobrevivia a este Set. A varredura roda uma vez por
        // sessão (SweepLegacyCrosshairAliases): repeti-la a cada
        // alias purgado na construção eram ~12,2 milhões de
        // chamadas PlayerPrefs (ver ConfirmedAbsentIds). Alias
        // nominal não gera a família determinística inteira aqui:
        // a varredura já apaga as formas core de todos os aliases
        // (ver DeleteCoreVariants) e só o exato/sem-espaços da
        // grafia recebida roda além disso. Grafia fora da lista
        // (leet/Unicode/partida) mantém a família da recebida,
        // p/ alcançar a forma base decodificada.
        private static bool DeleteCrosshairLayout(string elementId)
        {
            string crosshairId = CrosshairCanonicalId(elementId);
            var done = new HashSet<string>();
            bool existed = false;
            if (CrosshairSweepDone)
            {
                // Varredura da sessão já feita: as formas core de
                // todos os aliases já saíram nela, nominal ou não.
                // Gerar a família de novo a cada um dos ~107
                // aliases que o controlador purga na construção
                // (inclusive os 15 leet, que não têm canônico e
                // escapavam deste atalho: ~6,5 mil HasKey) era o
                // resto do custo. Só o exato/sem-espaços roda, p/
                // caixa mista fora das formas core ("mIrA") e p/ a
                // grafia disfarçada exata ("m1ra").
                existed |= DeleteSavedOnce(done, elementId);
                string trimmed = elementId.Trim();
                if (trimmed != elementId)
                    existed |= DeleteSavedOnce(done, trimmed);
                return existed;
            }
            if (crosshairId != null)
            {
                existed |= DeleteSavedOnce(done, elementId);
                string trimmed = elementId.Trim();
                if (trimmed != elementId)
                    existed |= DeleteSavedOnce(done, trimmed);
            }
            else
                existed |= DeleteReceivedVariants(elementId, done);
            existed |= SweepLegacyCrosshairAliases(done);
            return existed;
        }

        // Varredura dos aliases conhecidos da mira, uma vez por
        // sessão: a loja é a única escritora destas chaves no
        // processo e ela nunca grava a mira, então alias varrido
        // não volta a ter resíduo até o próximo processo (onde a
        // varredura roda de novo). Só as formas core de cada alias
        // (DeleteCoreVariants), NÃO o produto determinístico
        // inteiro: sufixo dígito × invólucro × separador misto ×
        // caixa por alias eram 54.932 HasKey nesta varredura
        // (62.432 na construção inteira, medida em harness sem
        // resíduo nenhum) a cada abertura do processo, p/ caçar
        // grafias ("crosshair9", "_mira_", "player_mira-container")
        // que nenhuma versão gravou — id de catálogo é string
        // fixa no código — e que nunca são lidas/aplicadas de
        // qualquer forma (Get da mira é sempre o padrão). Resíduo
        // sob grafia exata fora das formas core continua saindo
        // quando essa grafia é purgada/gravada (exato acima e
        // família da recebida). Devolve se alguma chave existia.
        private static bool SweepLegacyCrosshairAliases(
            HashSet<string> done)
        {
            if (CrosshairSweepDone) return false;
            bool existed = false;
            for (int i = 0; i < CrosshairIds.Length; i++)
                existed |= DeleteCoreVariants(
                    CrosshairIds[i], done);
            CrosshairSweepDone = true;
            if (existed) CrosshairSweepUnsaved = true;
            return existed;
        }

        /// <summary>Apaga as 4 chaves do elemento (sem disparar Changed).</summary>
        private static void DeleteSaved(string elementId)
        {
            string key = KeyPrefix + elementId;
            PlayerPrefs.DeleteKey(key + ".x");
            PlayerPrefs.DeleteKey(key + ".y");
            PlayerPrefs.DeleteKey(key + ".s");
            PlayerPrefs.DeleteKey(key + ".a");
        }

        // Apaga o alias legado e as variantes de caixa dele
        // ("crosshair"/"Crosshair"/"CROSSHAIR", "mira"/"Mira"/
        // "MIRA"): resíduo gravado com outra caixa nunca é lido
        // (IsCrosshairId), mas também nunca saía da purga, que só
        // apagava a grafia minúscula da lista. O conjunto `done`
        // é compartilhado pela purga inteira: os aliases se
        // sobrepõem (mira/miras/mira1...) e sem dedupe global a
        // purga da construção repetia DeleteKey à toa. Devolve
        // se alguma chave existia.
        // `full` = todas as caixas (forma nua); forma derivada
        // (sufixo/invólucro/separador misto) só exata/alta/baixa
        // — título por segmento sobre forma derivada
        // ("Cross_Hair1") é resíduo improvável e multiplicava
        // a purga da construção por ~3.
        private static bool DeleteCaseVariants(string alias,
            HashSet<string> done, bool full = true)
        {
            bool existed = DeleteSavedOnce(done, alias);
            string upper = alias.ToUpperInvariant();
            existed |= DeleteSavedOnce(done, upper);
            existed |= DeleteSavedOnce(done,
                alias.ToLowerInvariant());
            if (!full) return existed;
            if (alias.Length > 0)
            {
                string titled = char.ToUpperInvariant(alias[0]) +
                    alias.Substring(1);
                existed |= DeleteSavedOnce(done, titled);
                // Título por segmento ("Cross-Hair", "Player-Mira",
                // "Cross_Hair"): a forma só-primeira-letra não
                // alcançava o resíduo camelCase por segmento.
                var segmented = new StringBuilder(alias.Length);
                bool segmentStart = true;
                foreach (char c in alias)
                {
                    segmented.Append(segmentStart
                        ? char.ToUpperInvariant(c) : c);
                    segmentStart = c == '-' || c == '_' ||
                        c == '.' || c == ' ';
                }
                existed |= DeleteSavedOnce(done, segmented.ToString());
                // Primeiro segmento em caixa alta ("SLOT-Weapon",
                // "PLAYER-Mira"): nem título por segmento nem
                // caixa alta inteira alcançavam.
                int separator = alias.IndexOfAny(
                    new[] { '-', '_', '.', ' ' });
                if (separator > 0)
                {
                    string firstUpper =
                        alias.Substring(0, separator)
                            .ToUpperInvariant() +
                        segmented.ToString().Substring(separator);
                    existed |= DeleteSavedOnce(done, firstUpper);
                }
            }
            return existed;
        }

        private static readonly string[] LayoutSuffixes =
            { ".x", ".y", ".s", ".a" };

        private static bool DeleteSavedOnce(HashSet<string> done,
            string elementId)
        {
            if (!done.Add(elementId)) return false;
            // Já confirmado ausente/apagado nesta sessão e a loja
            // é a única escritora destas chaves (Set invalida o id
            // que grava): não repetir HasKey/DeleteKey — era
            // metade das ~12,2 milhões de chamadas da construção.
            if (ConfirmedAbsentIds.Contains(elementId)) return false;
            // DeleteKey só na chave que existe: apagar chave
            // ausente é no-op, mas custava 4 chamadas por variante
            // (eram 54.932 HasKey só numa varredura da mira antes
            // das formas core). O retorno
            // (alguma existia, inclusive resíduo parcial só com
            // ".x"/".a") é o mesmo de antes.
            string key = KeyPrefix + elementId;
            bool existed = false;
            for (int i = 0; i < LayoutSuffixes.Length; i++)
            {
                if (!PlayerPrefs.HasKey(key + LayoutSuffixes[i]))
                    continue;
                existed = true;
                PlayerPrefs.DeleteKey(key + LayoutSuffixes[i]);
            }
            ConfirmedAbsentIds.Add(elementId);
            return existed;
        }

        // Formas core de um id/alias: a grafia nominal e as
        // trocas de separador único/colado/camelCase dos
        // segmentos ("cross_hair"/"cross.hair"/"cross hair"/
        // "crosshair"/"CrossHair"/"crossHair" a partir de
        // "cross-hair") — as grafias que um id fixo no código
        // poderia plausivelmente ter tido numa versão anterior.
        private static List<string> BuildCoreForms(string alias)
        {
            var cores = new List<string>();
            AddTokenForm(cores, alias);
            if (alias.IndexOf('-') < 0) return cores;
            AddTokenForm(cores, alias.Replace('-', '_'));
            AddTokenForm(cores, alias.Replace('-', '.'));
            AddTokenForm(cores, alias.Replace('-', ' '));
            AddTokenForm(cores, alias.Replace("-", ""));
            string[] segments = alias.Split('-');
            var pascal = new StringBuilder(alias.Length);
            var camel = new StringBuilder(alias.Length);
            for (int i = 0; i < segments.Length; i++)
            {
                string segment = segments[i];
                if (segment.Length == 0) continue;
                string titled = char.ToUpperInvariant(segment[0]) +
                    segment.Substring(1);
                pascal.Append(titled);
                camel.Append(i == 0 ? segment : titled);
            }
            AddTokenForm(cores, pascal.ToString());
            AddTokenForm(cores, camel.ToString());
            return cores;
        }

        // Apaga só as formas core (cada uma nas caixas de
        // DeleteCaseVariants), sem o produto sufixo dígito ×
        // invólucro × separador misto da família determinística
        // inteira. É a purga da CONSTRUÇÃO (varredura da mira e
        // id legado aposentado): o produto inteiro custava
        // 54.932 HasKey só na varredura, a cada abertura do
        // processo e mesmo sem resíduo nenhum, p/ grafias que
        // nenhum catálogo gravou e que nunca são lidas. A família
        // inteira continua no caminho direto (grafia recebida
        // fora da lista, grupo/slot conhecido), onde ela roda uma
        // vez p/ um id só e alcança a forma base decodificada.
        private static bool DeleteCoreVariants(string alias,
            HashSet<string> done)
        {
            bool existed = false;
            var cores = BuildCoreForms(alias);
            for (int i = 0; i < cores.Count; i++)
                // Título por segmento só na grafia nominal
                // ("Player-Mira"); core derivado vai de
                // exata/alta/baixa ("cross_hair"/"CROSS_HAIR"/
                // "CrossHair") — título sobre derivado
                // ("Cross_Hair") é o mesmo produto improvável
                // que esta purga deixou de caçar.
                existed |= DeleteCaseVariants(cores[i], done,
                    i == 0);
            return existed;
        }

        // Apaga as variantes DETERMINÍSTICAS de um id/alias (a
        // PlayerPrefs não enumera chaves, então variante arbitrária
        // — "MÍRA", "guns1ght", "s-1-ght" — nunca é lida e sai no
        // primeiro Set/Reset dela): separador trocado/colado e
        // camelCase dos segmentos ("cross_hair"/"crosshair"/
        // "CrossHair"/"crossHair" a partir de "cross-hair",
        // "MiraCentral" de "mira-central"), sufixo dígito/plural
        // na forma base ("crosshair2"/"mira9"/"sight0"/
        // "crosshair01"/"mira-centrals" — antes só o "1") e
        // invólucro de espaço/tab/separador ("\tcrosshair\n",
        // "_crosshair", "-mira-", ".mira", espaço duplo), cada
        // uma nas caixas de DeleteCaseVariants. Resíduo sob
        // qualquer uma sobrevivia à purga p/ sempre.
        //
        // O produto é FECHADO: sufixo/prefixo/invólucro valem p/
        // cada core, não só p/ a forma base — "CrossHair1"/
        // "cross_hair1"/"_cross_hair"/" CrossHair "/
        // "1crosshair"/"mira1s"/"--mira--" sobreviviam porque
        // sufixo/invólucro só eram gerados sobre o alias com
        // hífen. Separador MISTO entre segmentos
        // ("player_mira-container") entra na forma nua, com o
        // produto de vãos limitado a 4 segmentos p/ a grafia
        // recebida com muitos segmentos não explodir a família
        // (ver abaixo). Devolve se alguma
        // chave existia; `done` compartilhado deduplica entre
        // aliases (ver DeleteCaseVariants).
        private static bool DeleteDeterministicVariants(string alias,
            HashSet<string> done = null)
        {
            if (done == null) done = new HashSet<string>();
            bool existed = false;
            var cores = BuildCoreForms(alias);
            if (alias.IndexOf('-') >= 0)
            {
                string[] segments = alias.Split('-');
                string[] separators = { "-", "_", ".", " ", "" };
                // Separador misto ("player_mira-container",
                // "player.mira_container"): todas as combinações
                // de separador por vão, forma nua — mas só até
                // 4 segmentos (5^3 = 125 formas). O produto é
                // exponencial no nº de segmentos e a grafia
                // recebida pode ter muitos: variante suportada
                // do slot ("s-l-o-t-m-e-dkit", 7 segmentos)
                // gerava 15.625 formas e 126.724 HasKey num Set
                // só (medido em harness; no aparelho, JNI por
                // chamada, é freeze/ANR — a mesma classe do
                // congelamento da purga da construção), e
                // "s-l-o-t-m-e-d-k-i-t" iria a milhões. Acima de
                // 4 segmentos entram só as formas com UM vão
                // trocado (linear: 4 por vão), além das core
                // (separador uniforme/colado/camelCase) e do
                // produto sufixo/invólucro abaixo: resíduo com
                // 2+ vãos misturados numa grafia de 5+ segmentos
                // fica órfão, mas nunca é lido/aplicado (leitura
                // é canônica e a da mira é sempre o padrão) —
                // mesmo compromisso da purga core. Id conhecido
                // (2 segmentos) e grafia recebida típica da mira
                // (≤4) mantêm a família idêntica à de antes.
                var mixed = new List<string>();
                if (segments.Length <= 4)
                {
                    mixed.Add(segments[0]);
                    for (int i = 1; i < segments.Length; i++)
                    {
                        var next = new List<string>();
                        foreach (string prefix in mixed)
                            foreach (string separator in separators)
                                next.Add(prefix + separator +
                                    segments[i]);
                        mixed = next;
                    }
                }
                else
                {
                    for (int gap = 1; gap < segments.Length; gap++)
                        foreach (string separator in separators)
                        {
                            if (separator == "-") continue;
                            var form = new StringBuilder(alias.Length);
                            for (int i = 0; i < segments.Length; i++)
                            {
                                if (i > 0)
                                    form.Append(i == gap
                                        ? separator : "-");
                                form.Append(segments[i]);
                            }
                            mixed.Add(form.ToString());
                        }
                }
                foreach (string form in mixed)
                    if (!cores.Contains(form))
                        existed |= DeleteCaseVariants(form, done, false);
            }
            // Produto fechado onde ele importa (sufixo dígito e
            // invólucro simétrico em cada core) sem explodir a
            // purga da construção: invólucro assimétrico/tab/
            // quebra e prefixo dígito só na forma base, abaixo.
            foreach (string core in cores)
            {
                existed |= DeleteCaseVariants(core, done);
                for (char digit = '0'; digit <= '9'; digit++)
                    existed |= DeleteCaseVariants(core + digit, done,
                        false);
                existed |= DeleteCaseVariants(" " + core + " ", done,
                    false);
                existed |= DeleteCaseVariants("_" + core + "_", done,
                    false);
                existed |= DeleteCaseVariants("-" + core + "-", done,
                    false);
            }
            for (char digit = '0'; digit <= '9'; digit++)
                existed |= DeleteCaseVariants(digit + alias, done,
                    false);
            existed |= DeleteCaseVariants(alias + "01", done,
                false);
            existed |= DeleteCaseVariants(alias + "s", done,
                false);
            existed |= DeleteCaseVariants(alias + "1s", done,
                false);
            existed |= DeleteCaseVariants(alias + "s1", done,
                false);
            string[] wrapped =
            {
                " " + alias, alias + " ",
                "  " + alias + "  ", "\t" + alias + "\t",
                "\t" + alias, alias + "\t", "\n" + alias,
                alias + "\n", "\t" + alias + "\n",
                "_" + alias, alias + "_",
                "." + alias, alias + ".",
                "--" + alias + "--", "__" + alias + "__",
                ".." + alias + "..",
            };
            foreach (string form in wrapped)
                existed |= DeleteCaseVariants(form, done, false);
            return existed;
        }

        // Variantes determinísticas da grafia RECEBIDA, não só
        // do alias/canônico: Set("guns1ght") apagava só o exato e
        // o resíduo "gunsight" ficava; PurgeLegacyLayout
        // ("si-ght") idem "sight"/"si_ght"; Set("slot-medk1t")
        // deixava "slot-medk1t1"/"Slot-Medk1t". A base é a
        // grafia recebida sem espaços, com camelCase partido
        // ("SlotWeapon" -> "slot-weapon"), separador unificado
        // em hífen e caixa baixa — a partir dela
        // DeleteDeterministicVariants gera a família inteira
        // (inclusive a forma colada/camel de volta). O exato e
        // o sem-espaços saem também, p/ grafia que a base não
        // reproduz ("MÍRA", "m/ra"). Só chamar em contexto de
        // purga (mira/conhecido/legado): a família inteira é
        // resíduo do mesmo elemento. `light` = só as formas core
        // de cada base (purga da construção do id aposentado,
        // ver DeleteCoreVariants); o exato/sem-espaços e as bases
        // derivadas são os mesmos nos dois modos.
        private static bool DeleteReceivedVariants(string elementId,
            HashSet<string> done = null, bool light = false)
        {
            if (done == null) done = new HashSet<string>();
            bool existed = DeleteSavedOnce(done, elementId);
            string trimmed = elementId.Trim();
            if (trimmed != elementId)
                existed |= DeleteSavedOnce(done, trimmed);
            var baseId = new StringBuilder(trimmed.Length + 4);
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (char.IsUpper(c) && i > 0 &&
                    (char.IsLower(trimmed[i - 1]) ||
                     char.IsDigit(trimmed[i - 1])))
                    baseId.Append('-');
                if (c == '_' || c == '.' || c == ' ' || c == '\t')
                    c = '-';
                baseId.Append(char.ToLowerInvariant(c));
            }
            string baseText = baseId.ToString();
            while (baseText.Contains("--"))
                baseText = baseText.Replace("--", "-");
            baseText = baseText.Trim('-');
            // Bases derivadas: leet/Unicode decodificado
            // ("guns1ght" -> "gunsight", "MÍRA" -> "mira",
            // "slot-medk1t" -> "slot-medkit") e sem sufixo
            // dígito/plural ("mira2"/"miras1" -> "mira") — a
            // família da grafia recebida sozinha não alcançava
            // o resíduo da forma base.
            var bases = new List<string>();
            AddTokenForm(bases, baseText);
            AddTokenForm(bases, DecodedBaseText(trimmed));
            for (int i = 0; i < bases.Count; i++)
            {
                string stem = bases[i].TrimEnd(
                    '0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
                AddTokenForm(bases, stem);
                if (stem.Length > 3 && stem.EndsWith("s"))
                    AddTokenForm(bases,
                        stem.Substring(0, stem.Length - 1));
            }
            foreach (string derived in bases)
                if (derived.Length > 0)
                    existed |= light
                        ? DeleteCoreVariants(derived, done)
                        : DeleteDeterministicVariants(derived, done);
            return existed;
        }

        // Grafia recebida com disfarce decodificado p/ a letra
        // (NormalizeIdText + leet dígito/símbolo + leitura
        // principal do placeholder ambíguo), separador em
        // hífen: base da família determinística do resíduo.
        private static string DecodedBaseText(string elementId)
        {
            string normalized = NormalizeIdText(elementId.Trim());
            var sb = new StringBuilder(normalized.Length);
            foreach (char c in normalized)
            {
                char decoded = LeetLetter(c);
                if (decoded == '\0') decoded = LeetSymbol(c);
                if (decoded != '\0')
                {
                    sb.Append(decoded);
                    continue;
                }
                switch (c)
                {
                    case '\u03BC': case '\u0574': sb.Append('m'); break;
                    case '\u03C5': sb.Append('u'); break;
                    case '\u0440': sb.Append('p'); break;
                    case '\u0441': sb.Append('c'); break;
                    case '\u0445': case '\u043D': case '\u0397':
                        sb.Append('h'); break;
                    case '\u03BD': case '\u0578': sb.Append('n'); break;
                    case '\u0438': sb.Append('i'); break;
                    case '\u0433': case '\u03B3': case '\u0263':
                        sb.Append('r'); break;
                    case '\u043B': sb.Append('l'); break;
                    case '\u03C3': case '\u057D': sb.Append('s'); break;
                    case '\u03C9': sb.Append('o'); break;
                    case '\u03C6': sb.Append('o'); break;
                    default:
                        if (char.IsLetterOrDigit(c))
                            sb.Append(char.ToLowerInvariant(c));
                        else if (sb.Length > 0 &&
                                 sb[sb.Length - 1] != '-')
                            sb.Append('-');
                        break;
                }
            }
            return sb.ToString().Trim('-');
        }

        // Grupo/slots conhecidos (chave canônica + piso efetivo).
        private static bool IsKnownId(string elementId)
        {
            if (elementId == QuickInventoryId) return true;
            for (int i = 0; i < QuickInventorySlotIds.Length; i++)
                if (elementId == QuickInventorySlotIds[i]) return true;
            return false;
        }

        /// <summary>
        /// Layout cru das PlayerPrefs (sem saneamento nem piso efetivo);
        /// ".a" ausente (layout anterior à opacidade) lê 1. Só chamar com
        /// chaves presentes (HasSavedKeys).
        /// </summary>
        private static HudElementLayout ReadSaved(string elementId)
        {
            string key = KeyPrefix + elementId;
            return new HudElementLayout(
                new Vector2(
                    PlayerPrefs.GetFloat(key + ".x", 0f),
                    PlayerPrefs.GetFloat(key + ".y", 0f)),
                PlayerPrefs.GetFloat(key + ".s", 1f),
                PlayerPrefs.GetFloat(key + ".a", 1f));
        }

        /// <summary>
        /// Opacidade EFETIVA do elemento p/ aplicar (piso grupo×slot na
        /// leitura, como <see cref="Get"/>; 1 se nunca personalizado ou
        /// se for a mira).
        /// </summary>
        public static float GetAlpha(string elementId)
        {
            return Get(elementId).Alpha;
        }

        /// <summary>
        /// Grava só a opacidade LÓGICA do elemento, preservando offset/
        /// escala salvos (uso programático/testes; na tela quem manda é o
        /// controlador, que mantém a prévia e só persiste no Salvar).
        /// Parte de <see cref="GetSaved"/>, não de <see cref="Get"/>:
        /// partir do valor efetivo gravaria a escala já elevada pelo piso
        /// e destruiria a escala salva do slot. O alpha gravado também é
        /// o lógico — a elevação do produto volta só na leitura.
        /// </summary>
        public static void SetAlpha(string elementId, float alpha)
        {
            if (string.IsNullOrEmpty(elementId)) return;
            HudElementLayout layout = GetSaved(elementId);
            layout.Alpha = alpha;
            Set(elementId, layout);
        }

        /// <summary>
        /// Remove o layout salvo de um elemento (volta ao padrão). P/ a
        /// mira, só apaga resíduo legado (ela não tem layout válido).
        /// </summary>
        public static void Reset(string elementId)
        {
            Set(elementId, HudElementLayout.Default);
        }

        /// <summary>
        /// Apaga um eventual layout "crosshair" gravado por uma versão
        /// anterior, em que a mira central ainda era personalizável
        /// (tamanho/opacidade). Correção do Fabio (2026-12-11): a mira fica
        /// FORA do sistema de personalização — sempre no centro, tamanho e
        /// opacidade padrão — então offset/escala/alpha antigos dela são
        /// removidos das PlayerPrefs e nunca aplicados. Chamado na
        /// construção do controlador, antes de qualquer leitura de layout.
        /// </summary>
        public static void PurgeLegacyCrosshairLayout()
        {
            // Todos os aliases legados conhecidos, não só "crosshair":
            // resíduo sob "mira"/"aimpoint"/"cross-hair" etc. também
            // nunca pode ser aplicado (o controlador já purgava um a
            // um; a loja garante sozinha). Direto no DeleteSaved + um
            // Save só: via PurgeLegacyLayout seria um PlayerPrefs.Save
            // por alias na construção do controlador. As formas
            // core de cada alias (caixa/camelCase/separador único/
            // colado) saem em DeleteCoreVariants — o produto
            // sufixo/invólucro/separador misto custava 54.932
            // HasKey por abertura do processo (ver
            // SweepLegacyCrosshairAliases). A varredura roda uma
            // vez por sessão (SweepLegacyCrosshairAliases)
            // e o Save só sai se algo foi apagado e ainda não
            // persistido — repetir a purga sem resíduo não grava
            // o arquivo das PlayerPrefs à toa.
            SweepLegacyCrosshairAliases(new HashSet<string>());
            if (CrosshairSweepUnsaved) Save();
        }

        /// <summary>
        /// Apaga o layout salvo de um id que saiu do catálogo (ex.:
        /// "slot-weapon", removido na fase 3 quando o SlotArma do
        /// inventário rápido deixou de existir), p/ não deixar resíduo
        /// nas PlayerPrefs nem reaplicar se o id um dia voltar com outro
        /// significado. Chamado na construção do controlador.
        /// </summary>
        public static void PurgeLegacyLayout(string elementId)
        {
            if (string.IsNullOrEmpty(elementId)) return;
            if (IsBlankId(elementId))
            {
                if (DeleteBlankVariants(elementId)) Save();
                return;
            }
            if (IsCrosshairId(elementId))
            {
                // Mira: apaga sem exigir a chave ".s" — resíduo parcial
                // (só ".x"/".a", sem ".s") também sai, e Set da mira não
                // dispara Changed, então purgar à toa é inofensivo.
                // Save só se algo saiu (ou a varredura da sessão
                // apagou e ainda não persistiu): o controlador
                // purga ~110 aliases na construção e cada Save
                // grava o arquivo das PlayerPrefs inteiro.
                if (DeleteCrosshairLayout(elementId) ||
                    CrosshairSweepUnsaved)
                    Save();
                return;
            }
            // HasSavedKeys, não HasSavedLayout: este último devolve false
            // p/ a mira (fora do catálogo) e a purga dela nunca rodaria.
            // Variante do grupo/slot purga a chave canônica E o
            // resíduo sob a própria variante recebida (e a forma
            // sem espaços): purgar só a canônica deixava
            // "slot-medk1t" órfão nas PlayerPrefs p/ sempre, e
            // nem rodava se só a variante tivesse resíduo.
            string canonicalId = CanonicalKnownId(elementId);
            if (IsKnownId(canonicalId))
            {
                // Sem o early-return de chaves: resíduo só sob uma
                // variante determinística ("SlotMedkit") não tem
                // chave canônica/recebida e sobrevivia à purga.
                // Changed como no Reset (canônico + slots do grupo).
                var done = new HashSet<string>();
                DeleteReceivedVariants(elementId, done);
                DeleteDeterministicVariants(canonicalId, done);
                Changed?.Invoke(canonicalId);
                string[] childIds = ChildIdsOf(canonicalId);
                for (int i = 0; i < childIds.Length; i++)
                    Changed?.Invoke(childIds[i]);
                Save();
                return;
            }
            // Legado desconhecido idem, sem early-return: o
            // early-return por chave exata deixava resíduo só
            // sob variante ("SlotWeapon"/"slot_weapon" purgando
            // "slot-weapon") p/ sempre. Só as formas core
            // (`light`): esta purga roda na construção a cada
            // abertura do processo e a família inteira custava
            // 964 HasKey p/ um id só, atrás de sufixo/invólucro
            // que nenhum catálogo gravou e que nunca é lido —
            // se o id um dia voltar, a grafia nominal/core já
            // saiu e é ela que a leitura alcançaria.
            // Changed/Save só se algo existia, como antes.
            if (!DeleteReceivedVariants(elementId, null, true))
                return;
            Changed?.Invoke(elementId);
            Save();
        }

        /// <summary>Remove os layouts salvos de todos os ids informados.</summary>
        public static void ResetAll(IEnumerable<string> elementIds)
        {
            if (elementIds == null) return;
            foreach (string id in elementIds) Reset(id);
        }

        /// <summary>Persiste em disco (PlayerPrefs.Save).</summary>
        public static void Save()
        {
            PlayerPrefs.Save();
            CrosshairSweepUnsaved = false;
        }

        /// <summary>
        /// Saneia valores vindos de PlayerPrefs/arrasto: NaN/infinito viram
        /// padrão (Mathf.Clamp(NaN) devolve NaN e quebraria o RectTransform),
        /// a escala é limitada a [<see cref="MinScale"/>, <see cref="MaxScale"/>],
        /// a opacidade a [<see cref="MinAlpha"/>, <see cref="MaxAlpha"/>] e o
        /// offset a ±<see cref="MaxOffsetX"/>/±<see cref="MaxOffsetY"/>
        /// (canvas de referência inteiro; além disso o elemento some
        /// da tela e não volta).
        /// Só o piso INDIVIDUAL: p/ filho de grupo use a sobrecarga com id
        /// ou <see cref="SanitizeEffective"/>, que impõem o piso do produto.
        /// </summary>
        public static HudElementLayout Sanitize(HudElementLayout layout)
        {
            float x = IsFinite(layout.Offset.x) ? layout.Offset.x : 0f;
            float y = IsFinite(layout.Offset.y) ? layout.Offset.y : 0f;
            float scale = IsFinite(layout.Scale) ? layout.Scale : 1f;
            float alpha = IsFinite(layout.Alpha) ? layout.Alpha : 1f;
            return new HudElementLayout(
                new Vector2(
                    Mathf.Clamp(x, -MaxOffsetX, MaxOffsetX),
                    Mathf.Clamp(y, -MaxOffsetY, MaxOffsetY)),
                Mathf.Clamp(scale, MinScale, MaxScale),
                Mathf.Clamp(alpha, MinAlpha, MaxAlpha));
        }

        /// <summary>
        /// <see cref="Sanitize(HudElementLayout)"/> + piso efetivo do
        /// elemento: se ele é filho de um grupo personalizável conhecido,
        /// escala/opacidade são elevadas até o produto com o grupo SALVO
        /// atingir <see cref="MinEffectiveScale"/>/
        /// <see cref="MinEffectiveAlpha"/>. Elemento sem grupo pai (a
        /// maioria) volta só com o piso individual. Atenção: usa o grupo
        /// salvo, não uma prévia em edição — p/ prévia use
        /// <see cref="SanitizeEffective"/> com os valores atuais do grupo.
        /// Resultado é p/ aplicar na tela, não p/ regravar (ver
        /// <see cref="GetSaved"/>). A mira devolve o padrão: ela
        /// não tem layout personalizável em caminho nenhum.
        /// </summary>
        public static HudElementLayout Sanitize(string elementId,
            HudElementLayout layout)
        {
            // Nulo/vazio idem blank/mira: devolvia o layout
            // saneado (Get/Set já tratavam, esta sobrecarga não).
            if (string.IsNullOrEmpty(elementId) ||
                IsBlankId(elementId) || IsCrosshairId(elementId))
                return HudElementLayout.Default;
            layout = Sanitize(layout);
            string parentId = ParentIdOf(CanonicalKnownId(elementId));
            if (parentId == null) return layout;
            // Grupo pelo valor LÓGICO salvo (ele não tem grupo pai, então
            // não há recursão nem elevação dupla).
            HudElementLayout parent = GetSaved(parentId);
            return SanitizeEffective(layout, parent.Alpha, parent.Scale);
        }

        /// <summary>
        /// Piso efetivo puro (sem PlayerPrefs): eleva escala/opacidade do
        /// filho até <c>grupo × filho</c> atingir
        /// <see cref="MinEffectiveScale"/>/<see cref="MinEffectiveAlpha"/>,
        /// sem passar dos tetos individuais. É o que a prévia do editor
        /// deve aplicar com alpha/escala ATUAIS (ainda não salvos) do
        /// grupo, p/ o slot não sumir/encolher demais durante a edição.
        /// <paramref name="ancestorAlpha"/>/<paramref name="ancestorScale"/>
        /// são os do grupo personalizável — NÃO o alpha da raiz do HUD
        /// (0 em menus é intencional e nenhum filho compensa). Podem
        /// ser o produto CUMULATIVO de ancestrais (a prévia do
        /// controlador dobra a cadeia grupo -> ... -> topo e passa o
        /// produto renderizado), inclusive abaixo do piso individual:
        /// nesse caso o filho sobe até o teto dele, o máximo que ele
        /// pode compensar.
        /// </summary>
        public static HudElementLayout SanitizeEffective(
            HudElementLayout layout, float ancestorAlpha, float ancestorScale)
        {
            layout = Sanitize(layout);
            // Ancestral NÃO é clampado ao piso/teto individual antes
            // de dividir: produto cumulativo de escala 0,36
            // (0,60 × 0,60) clampado p/ 0,60 exigia filho só 1,0 e o
            // produto final ficava 0,36, quando o filho podia subir
            // a 1,60 e chegar a 0,576. Sem o clamp, a divisão pede
            // 1,67 e o teto do filho limita a 1,60 — o piso pode
            // continuar inalcançável com ancestral fundo demais,
            // mas a compensação é a máxima possível. Inválido
            // (NaN/infinito/<=0) vale 1 = sem ancestral.
            float groupAlpha = IsFinite(ancestorAlpha) &&
                ancestorAlpha > 0f ? ancestorAlpha : 1f;
            float groupScale = IsFinite(ancestorScale) &&
                ancestorScale > 0f ? ancestorScale : 1f;
            // Menor filho que mantém o produto no piso; grupo no piso
            // (0,15/0,60) exige filho 1,0.
            float minChildAlpha = Mathf.Clamp(
                MinEffectiveAlpha / groupAlpha, MinAlpha, MaxAlpha);
            float minChildScale = Mathf.Clamp(
                MinEffectiveScale / groupScale, MinScale, MaxScale);
            layout.Alpha = Mathf.Max(layout.Alpha, minChildAlpha);
            layout.Scale = Mathf.Max(layout.Scale, minChildScale);
            return layout;
        }

        /// <summary>
        /// Id do grupo personalizável que contém o elemento (e cujo
        /// alpha/escala multiplicam os dele), ou null se ele não é filho
        /// de grupo conhecido. Espelha os caminhos do catálogo
        /// (InventarioRapido/Slot*); manter em sincronia se o catálogo
        /// ganhar outro aninhamento grupo×slot.
        /// </summary>
        private static string ParentIdOf(string elementId)
        {
            // Fonte única dos ids dos slots (QuickInventorySlotIds): pai e
            // filhos nunca dessincronizam entre si nesta loja.
            for (int i = 0; i < QuickInventorySlotIds.Length; i++)
                if (elementId == QuickInventorySlotIds[i])
                    return QuickInventoryId;
            return null;
        }

        /// <summary>Ids dos slots contidos no grupo, ou vazio.</summary>
        private static string[] ChildIdsOf(string elementId)
        {
            return elementId == QuickInventoryId
                ? QuickInventorySlotIds
                : Array.Empty<string>();
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
