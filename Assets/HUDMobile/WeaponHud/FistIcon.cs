using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.WeaponHud
{
    /// <summary>
    /// ÍCONE DO PUNHO (slot mão/punho do card de armas; clicar desarma).
    /// Desenhado 100% por código, sem asset externo, no mesmo padrão SDF
    /// dos outros ícones do HUD (BackpackIcons, ActionButtonIcons):
    /// funções de distância assinada com anti-aliasing de ~1px,
    /// coordenadas normalizadas 0..1, y p/ cima.
    ///
    /// VISUAL (polimento): punho SÓLIDO e LARGO, como a referência —
    /// silhueta cheia ocupando quase toda a textura (x≈0,08–0,93,
    /// y≈0,11–0,93), em vez do contorno estreito anterior, que sumia
    /// no slot ao lado das armas largas. Os detalhes (separações entre
    /// os dedos, dobra dos dedos, polegar atravessado) são SULCOS
    /// transparentes recortados na silhueta, grossos o bastante
    /// (≈13px na textura de 256, ≈2,3px num slot de 44, ≈1,7px
    /// num de 32, ≈1,3px num de 24) p/ o punho ler em tamanho de
    /// slot: simulando a média de área (mip) da redução, o sulco
    /// central mantém contraste de alfa ≈0,49 contra o dedo num
    /// slot de 32 (≈0,36 num de 24), em vez de fechar numa mancha
    /// só. A textura tem
    /// mipmaps (filtro trilinear): sem eles, o bilinear numa redução
    /// de 256→32 amostra só ~4 texels por pixel de tela e os sulcos
    /// somem ou cintilam conforme a posição; com mips, cada nível é
    /// a média da área e o sulco vira uma linha cinza estável em
    /// vez de desaparecer. O RGB é branco em toda a textura
    /// (inclusive no transparente), então a média dos mips não
    /// cria franja escura nas bordas.
    ///
    /// PESO VISUAL: branco puro, sem neon, mas com alfa de
    /// preenchimento <see cref="FillAlpha"/> (0,55 ≈ 140/255) — o
    /// mesmo alfa dos ícones reais das armas do template
    /// (Assets/Shooter/Art/Textures/icon_*.png). Um punho sólido em
    /// alfa cheio brilhava muito mais que a fileira (luminância 255
    /// contra ~150 das armas); a 0,55 ele iguala o peso das vizinhas
    /// sem perder a leitura, porque a silhueta larga e os sulcos
    /// carregam o desenho. O estado do slot continua se controlando
    /// pelo Image.color (ex.: esmaecer quando não selecionado), que
    /// multiplica este alfa igual ao das armas. ApplyTo não mexe em
    /// cor nem em raycastTarget — isso continua sendo do card.
    ///
    /// COMO O PUNHO É DESENHADO (punho de frente, dedos dobrados):
    /// - Silhueta = união de: dorso da mão largo (retângulo
    ///   arredondado), 4 nós dos dedos no topo (círculos; médio mais
    ///   alto, mindinho menor e mais baixo), com recortes circulares
    ///   nos cantos inferiores afinando a base/pulso.
    /// - Sulcos (transparentes): separações verticais entre os dedos,
    ///   arco suave da dobra dos dedos e o contorno do polegar
    ///   atravessado na frente (cápsula diagonal que nasce na lateral
    ///   esquerda e termina em ponta arredondada no centro).
    ///
    /// API P/ O CARD:
    ///   slotIcon.sprite = FistIcon.Sprite;      // ou:
    ///   FistIcon.ApplyTo(slotIcon);             // sprite + preserveAspect
    /// Sprite quadrado 256×256, pivô no centro, gerado uma vez e
    /// cacheado (a mesma instância em toda chamada — há código que
    /// compara por identidade, ex.: sprite == FistIcon.Sprite). O
    /// cache testa o PAR (s_Sprite + s_Texture) com o == da Unity,
    /// não com ??=: se um dos dois for destruído (troca de cena,
    /// play sem domain reload, UnloadUnusedAssets), a referência
    /// vira "fake null" — não é null de verdade e o ??= devolveria
    /// o objeto destruído. A validação nunca lê sprite.texture
    /// (wrapper a cada cache hit): lê os dois campos e, na textura
    /// do campo, o estado que o desenho pressupõe. Isso porque
    /// sprite.texture é read-only, mas a textura por trás dele é
    /// pública e mutável: filterMode/wrapMode por eixo/anisoLevel/
    /// mipMapBias/hideFlags têm setter (um scaler de qualidade que
    /// varre as texturas, por ex., rebaixaria o trilinear p/
    /// bilinear/point e os sulcos voltariam a sumir/cintilar no
    /// slot, e um mipMapBias alto borraria o punho p/ o mip 1×1) e
    /// UpdateExternalTexture troca a textura nativa por outra de
    /// tamanho/mips/formato quaisquer, com o sprite apontando p/
    /// um rect de 256 que já não existe — sem alfa, o punho viraria
    /// um quadrado opaco. Sem conferir, o par vivo-mas-corrompido
    /// era devolvido p/ sempre — era o único estrago sem autocura
    /// (morte de um dos dois e falha de criação já se recuperam).
    /// Estado mutável divergente é restaurado no lugar (identidade
    /// do sprite preservada, sem re-rasterizar), em melhor esforço
    /// por propriedade: um setter lançando não pode envenenar o
    /// getter e esconder um sprite válido atrás de exceção a cada
    /// acesso (o próximo acesso tenta restaurar de novo; se o
    /// estrago acabar matando o cache, o rebuild se autocura).
    /// Divergência estrutural (largura/altura/mips/formato — ou a
    /// própria leitura de validação lançando, que sem isso
    /// envenenaria o getter sobre a mesma textura) evicta o par e
    /// rasteriza de novo,
    /// destruindo o par velho p/ quem cacheou o sprite por fora
    /// (ex.: o updater) ver a textura morrer e reler o getter.
    /// São leituras nativas sem alocação, e o getter não é caminho
    /// de frame (o updater cacheia o sprite; ApplyTo/Repair rodam
    /// em troca de slot/rebuild). Textura e sprite nascem
    /// HideAndDontSave (inclui DontUnloadUnusedAsset): o cache
    /// sobrevive a rebuild do HUD, troca de cena e
    /// UnloadUnusedAssets mesmo quando só o
    /// campo estático o referencia, e nunca é serializado em cena/
    /// prefab — rebuild é cache hit, sem re-rasterizar nem alocar.
    /// Se só o sprite morrer, o rebuild reusa a textura viva — não
    /// re-rasteriza os 65k pixels, não aloca array nem Texture2D
    /// nova; só nasce o wrapper Sprite (inevitável, é o objeto que
    /// morreu). Se a textura morrer (sprite vivo mas quebrado, sem
    /// imagem), o sprite órfão é destruído p/ não vazar um objeto
    /// HideAndDontSave inalcançável, e aí sim rasteriza de novo —
    /// ainda sem alocar array, escrevendo no buffer estático
    /// reutilizado (s_Pixels). Os campos são zerados ANTES de
    /// reconstruir (Destroy em jogo é diferido: sem zerar, uma
    /// falha no meio deixaria o campo apontando p/ objeto pendente
    /// de destruição e o retry destruiria o mesmo objeto de novo),
    /// e falha de upload/criação destrói o objeto recém-nascido em
    /// vez de vazar um HideAndDontSave inalcançável — com a textura
    /// já publicada no cache, ela é mantida p/ o retry reusar sem
    /// re-rasterizar, mas só por um retry: uma segunda falha
    /// consecutiva de criação sobre a mesma textura a evicta,
    /// senão uma textura viva-mas-inválida p/ Sprite.Create
    /// envenenaria o getter, lançando a cada acesso sem nunca
    /// re-rasterizar. <see cref="Prewarm"/> gera o ícone na
    /// montagem do HUD p/ a primeira troca p/ desarmado não
    /// rasterizar no meio do jogo. Como o desenho
    /// agora é quase quadrado e ocupa a textura toda, com
    /// preserveAspect ele preenche o slot pela
    /// menor dimensão sem parecer pequeno ao lado das armas.
    /// </summary>
    public static class FistIcon
    {
        /// <summary>Lado da textura gerada, em px.</summary>
        public const int TextureSize = 256;

        // Alfa do preenchimento sólido: iguala o alfa (~140/255) dos
        // ícones das armas p/ o punho não brilhar mais que a fileira.
        private const float FillAlpha = 0.55f;

        // Meia-largura dos sulcos transparentes, em unidades
        // normalizadas (0..1): ≈13px de largura na textura de 256
        // (≈2,3px num slot de 44, ≈1,7px num de 32, ≈1,3px num de
        // 24 — abaixo disso a separação dos dedos fecha na média
        // dos mips e o punho vira uma mancha; muito acima, os dedos
        // afinam e o desenho perde a silhueta cheia).
        private const float GrooveHalfWidth = 0.026f;

        // Buffer de rasterização reutilizado por todo Build: nenhum
        // rebuild aloca Color[TextureSize²] novo (≈1MB de lixo por
        // geração no código anterior). Color32 basta (o desenho é
        // branco + alfa) e SetPixels32 sobe direto p/ RGBA32.
        // Retém 256KB enquanto o tipo viver — mesmo custo/padrão do
        // buffer de ActionButtonIcons. Só a main thread escreve
        // aqui (Build só é chamado pelo getter, que usa API Unity),
        // então não há corrida nem reentrância a proteger.
        private static readonly Color32[] s_Pixels =
            new Color32[TextureSize * TextureSize];

        private static Sprite s_Sprite;

        // Cache da textura separado do sprite: se só o sprite for
        // destruído, o rebuild reusa esta textura (HideAndDontSave,
        // sobrevive sozinha) sem re-rasterizar nem alocar Texture2D.
        private static Texture2D s_Texture;

        // Uma falha de CreateSprite sobre a textura cacheada pode
        // ser transitória (ex.: device gráfico perdido no frame):
        // a textura é mantida p/ um retry barato, sem re-rasterizar.
        // Mas uma SEGUNDA falha consecutiva sobre a MESMA textura
        // indica causa determinística na própria textura (viva no
        // ==, íntegra nas dimensões/mips/formato — divergência
        // nem chega aqui, o getter evicta antes — mas inválida p/
        // Sprite.Create, ex.: upload que falhou sem lançar):
        // manter o cache envenenaria o getter p/
        // sempre, lançando a cada acesso sem nunca re-rasterizar.
        // Nesse caso a textura é evictada (OnCreateSpriteFailed) e
        // o próximo acesso rasteriza do zero. Zerado em todo
        // sucesso e a cada textura nova publicada.
        private static bool s_TextureCreateFailed;

        /// <summary>
        /// Sprite do punho (sólido branco esmaecido, sulcos e fundo
        /// transparentes), gerado na primeira chamada e cacheado.
        /// Cache hit não aloca nada (só leituras nativas de
        /// validação); rebuild com a textura viva e íntegra só
        /// recria o wrapper Sprite.
        /// </summary>
        public static Sprite Sprite
        {
            get
            {
                // == da Unity de propósito (não ??=): detecta também
                // o objeto destruído ("fake null"). Valida o PAR
                // pelos campos, sem ler sprite.texture (wrapper a
                // cada hit); sprite vivo com a textura morta cai
                // fora aqui porque o campo da textura vira fake-null
                // junto com ela. Par vivo mas com a textura
                // estruturalmente divergente (ver a doc da classe)
                // também não é hit: cai na evicção abaixo.
                if (s_Sprite != null && s_Texture != null &&
                    TextureIntact())
                {
                    RestoreMutableState();
                    return s_Sprite;
                }

                // Só o sprite morreu e a textura está íntegra: reusa
                // a textura, sem re-rasterizar e sem alocar
                // array/Texture2D. Zera antes: se CreateSprite
                // falhar, o retry parte de miss limpo (textura viva,
                // sprite null) em vez de apontar p/ o fake-null
                // anterior. Textura divergente não entra aqui:
                // criar sprite sobre ela só geraria um rect errado
                // cacheado ou uma falha determinística a evictar na
                // segunda tentativa — evicta já, abaixo.
                if (s_Texture != null && TextureIntact())
                {
                    RestoreMutableState();
                    s_Sprite = null;
                    try
                    {
                        s_Sprite = CreateSprite(s_Texture);
                    }
                    catch
                    {
                        // 1ª falha: mantém a textura p/ retry barato;
                        // 2ª consecutiva: evicta (ver o campo).
                        OnCreateSpriteFailed();
                        throw;
                    }
                    s_TextureCreateFailed = false;
                    return s_Sprite;
                }

                // Textura morta ou divergente: um sprite vivo aqui
                // está quebrado (sem imagem, ou rect sobre uma
                // textura que já não é a desenhada) e, sendo
                // HideAndDontSave, vazaria se só trocássemos a
                // referência — destrói os sobreviventes. A textura
                // divergente também morre (não só sai do campo):
                // quem cacheou o sprite velho por fora só relê o
                // getter quando a textura dele vira fake-null.
                // Zera os campos ANTES de destruir/reconstruir:
                // Destroy em jogo é diferido e pode falhar, então
                // sem isto uma falha deixaria campo apontando p/
                // objeto pendente de destruição e o próximo acesso
                // tentaria destruí-lo de novo em vez de reconstruir.
                // (Se o Build publicar a textura e falhar criando o
                // sprite, s_Texture fica viva e o retry cai no ramo
                // de reuso acima.)
                Sprite staleSprite = s_Sprite;
                Texture2D staleTexture = s_Texture;
                s_Sprite = null;
                s_Texture = null;
                s_TextureCreateFailed = false;
                DestroyCached(staleSprite);
                DestroyCached(staleTexture);
                s_Sprite = Build();
                return s_Sprite;
            }
        }

        /// <summary>
        /// Gera e cacheia o punho de uma vez. Chamar na montagem do
        /// HUD evita rasterizar (256×256 SDF) na primeira troca p/
        /// desarmado. Idempotente: com o par cacheado e íntegro é
        /// só a validação do getter — não aloca nem rasteriza nada,
        /// então pode ser chamado a cada rebuild.
        /// </summary>
        public static void Prewarm()
        {
            _ = Sprite;
        }

        // A textura cacheada ainda é a que o Build desenhou?
        // Pressupõe s_Texture viva (quem chama testa o fake-null
        // antes, em curto-circuito). Dimensões, cadeia de mips e
        // formato são o que o rect do sprite, a redução a tamanho
        // de slot e o alfa dos sulcos pressupõem; divergência só
        // vem de fora (a textura é pública via Sprite.texture —
        // ex.: UpdateExternalTexture trocando a nativa por outra
        // de mesmo tamanho mas sem alfa), porque
        // Resize/Reinitialize exigem textura legível e esta nasce
        // não-legível. Leitura lançando conta como divergência:
        // propagar envenenaria o getter, lançando a cada acesso
        // sobre a mesma textura sem nunca evictar; como divergência,
        // o getter evicta o par e rasteriza uma textura nova (se a
        // causa for transitória/contextual, o Build lança do mesmo
        // jeito, sem cache envenenado). Leituras nativas sem
        // alocação.
        private static bool TextureIntact()
        {
            try
            {
                // 256 = 2^8: cadeia cheia tem 9 níveis (256..1).
                return s_Texture.width == TextureSize &&
                       s_Texture.height == TextureSize &&
                       s_Texture.mipmapCount == 9 &&
                       s_Texture.format == TextureFormat.RGBA32;
            }
            catch
            {
                return false;
            }
        }

        // Estado mutável que o desenho pressupõe, restaurado no
        // lugar quando algo por fora o mexeu via Sprite.texture
        // (filterMode/wrapMode por eixo/anisoLevel/mipMapBias/
        // hideFlags têm setter público): sem isto, um rebaixamento
        // p/ bilinear/point, um mipMapBias alto ou um hideFlags
        // limpo (UnloadUnusedAssets passaria a poder destruir o
        // cache) ficava p/ sempre, porque o par continuava "vivo"
        // e todo acesso era hit. wrapMode sozinho não basta: o
        // getter dele lê só o eixo U, então um wrapModeV mexido
        // passava despercebido. Só escreve o que diverge, p/ hit
        // íntegro não sujar nada; identidade do sprite preservada.
        // Melhor esforço por propriedade, sem log: restauração é
        // cosmética perto de devolver o ícone, e um setter/getter
        // lançando aqui envenenaria o getter — sprite válido
        // inacessível e exceção propagando p/ a troca de slot
        // (armado/desarmado) a cada acesso, sem nunca chegar na
        // autocura. Falha isolada só adia a restauração p/ o
        // próximo acesso; sem log p/ não spammar nem reentrar no
        // getter via log handler a cada hit. Pressupõe o par
        // íntegro e s_Texture viva; no ramo de reuso o sprite
        // ainda é o fake-null anterior, então o hideFlags dele só
        // é conferido com sprite vivo.
        private static void RestoreMutableState()
        {
            try
            {
                if (s_Texture.filterMode != FilterMode.Trilinear)
                    s_Texture.filterMode = FilterMode.Trilinear;
            }
            catch { }
            try
            {
                if (s_Texture.wrapModeU != TextureWrapMode.Clamp)
                    s_Texture.wrapModeU = TextureWrapMode.Clamp;
            }
            catch { }
            try
            {
                if (s_Texture.wrapModeV != TextureWrapMode.Clamp)
                    s_Texture.wrapModeV = TextureWrapMode.Clamp;
            }
            catch { }
            try
            {
                if (s_Texture.wrapModeW != TextureWrapMode.Clamp)
                    s_Texture.wrapModeW = TextureWrapMode.Clamp;
            }
            catch { }
            try
            {
                if (s_Texture.anisoLevel != 1)
                    s_Texture.anisoLevel = 1;
            }
            catch { }
            try
            {
                if (s_Texture.mipMapBias != 0f)
                    s_Texture.mipMapBias = 0f;
            }
            catch { }
            try
            {
                if (s_Texture.hideFlags != HideFlags.HideAndDontSave)
                    s_Texture.hideFlags = HideFlags.HideAndDontSave;
            }
            catch { }
            try
            {
                if (s_Sprite != null &&
                    s_Sprite.hideFlags != HideFlags.HideAndDontSave)
                    s_Sprite.hideFlags = HideFlags.HideAndDontSave;
            }
            catch { }
        }

        /// <summary>
        /// Destroy diferido em jogo; imediato em edit mode, onde
        /// Destroy só loga erro e não destrói. Null/fake-null é
        /// no-op (não loga nem tenta destruir de novo). Melhor
        /// esforço, nunca lança: é limpeza chamada também de dentro
        /// de catch (Build/CreateSprite) e antes de reconstruir —
        /// uma falha aqui (ex.: fora da main thread, contexto onde
        /// DestroyImmediate é proibido) não pode mascarar a exceção
        /// original nem bloquear a reconstrução; no pior caso vaza
        /// um objeto HideAndDontSave já fora do cache, e o próximo
        /// acesso parte dos campos já zerados por quem chama.
        /// </summary>
        private static void DestroyCached(Object obj)
        {
            if (obj == null)
                return;
            try
            {
                if (Application.isPlaying)
                    Object.Destroy(obj);
                else
                    Object.DestroyImmediate(obj);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning(
                    "FistIcon: falha ao destruir objeto do cache: " +
                    e.Message);
            }
        }

        /// <summary>
        /// Aplica o ícone num <see cref="Image"/> do slot: define o
        /// sprite e liga preserveAspect (sem deformar). Não altera cor
        /// nem raycastTarget.
        /// </summary>
        public static void ApplyTo(Image image)
        {
            // == da Unity: Image destruído (fake-null) também cai
            // aqui, sem tocar em objeto morto.
            if (image == null)
                return;
            // Só atribui o que muda: reaplicar no mesmo Image (ex.:
            // rebuild parcial do HUD) não suja o canvas à toa. O
            // != da Unity também troca um sprite atual destruído
            // (fake-null != sprite vivo), então a troca p/ o punho
            // nunca fica presa num sprite morto exibindo vazio.
            Sprite sprite = Sprite;
            if (image.sprite != sprite)
                image.sprite = sprite;
            if (!image.preserveAspect)
                image.preserveAspect = true;
        }

        // ------------------------------------------------------------------ desenho

        private static Sprite Build()
        {
            // Escreve no buffer estático: rebuild não aloca array.
            // Todos os pixels são sobrescritos (RGB branco sempre,
            // inclusive no transparente — ver doc da classe), então
            // resíduo de uma geração anterior nunca vaza p/ a nova.
            Color32[] pixels = s_Pixels;
            for (int py = 0; py < TextureSize; py++)
            for (int px = 0; px < TextureSize; px++)
            {
                float x = (px + 0.5f) / TextureSize;
                float y = (py + 0.5f) / TextureSize;

                // Silhueta sólida menos os sulcos: dentro do punho e
                // fora dos sulcos => alfa cheio (× FillAlpha).
                float d = Mathf.Max(Silhouette(x, y), -Grooves(x, y));
                float alpha = Mathf.Clamp01(0.5f - d * TextureSize) * FillAlpha;
                pixels[py * TextureSize + px] =
                    new Color32(255, 255, 255, (byte)(alpha * 255f + 0.5f));
            }

            // mipChain: true + trilinear p/ a redução a tamanho de
            // slot usar a média da área (sulcos estáveis, sem
            // cintilar). HideAndDontSave como primeiro setter (não
            // depois do upload): não há janela em que um unload
            // entre a criação e a marcação destrua a textura.
            // Apply(updateMipmaps, makeNoLongerReadable) gera os
            // mips e libera a cópia de CPU dos pixels.
            // tex nasce null e construção + setters ficam dentro do
            // try: com object initializer, um setter lançando
            // deixaria a textura recém-nascida sem referência
            // alcançável p/ destruir (vazamento fora do catch).
            Texture2D tex = null;
            try
            {
                tex = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, true);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.name = "FistIcon";
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Trilinear;
                // Explícitos p/ o RestoreMutableState restaurar p/
                // um estado definido aqui, não p/ um default
                // presumido da engine.
                tex.anisoLevel = 1;
                tex.mipMapBias = 0f;
                tex.SetPixels32(pixels);
                tex.Apply(true, true);
            }
            catch
            {
                // Ainda não publicada no cache: sem destruir, a
                // textura HideAndDontSave vazaria inalcançável.
                // (DestroyCached ignora o null se o construtor
                // lançou antes de devolver a textura.)
                DestroyCached(tex);
                throw;
            }

            // Publica a textura no cache antes de criar o sprite:
            // se a criação falhar, ela continua reutilizável (o
            // retry do getter reusa sem re-rasterizar) em vez de
            // vazar um HideAndDontSave inalcançável — mas só por um
            // retry: a segunda falha consecutiva sobre ela a
            // evicta (OnCreateSpriteFailed).
            s_Texture = tex;
            s_TextureCreateFailed = false;
            try
            {
                return CreateSprite(tex);
            }
            catch
            {
                OnCreateSpriteFailed();
                throw;
            }
        }

        // Registra uma falha de CreateSprite sobre s_Texture: na
        // primeira só marca (o retry reusa a textura); na segunda
        // consecutiva, evicta a textura — zera o campo antes de
        // destruir, pelo mesmo motivo do getter (Destroy diferido
        // + falha não pode deixar campo apontando p/ objeto
        // pendente) — p/ o próximo acesso re-rasterizar em vez de
        // lançar p/ sempre sobre a mesma textura inválida.
        private static void OnCreateSpriteFailed()
        {
            if (!s_TextureCreateFailed)
            {
                s_TextureCreateFailed = true;
                return;
            }
            Texture2D tex = s_Texture;
            s_Texture = null;
            s_TextureCreateFailed = false;
            DestroyCached(tex);
        }

        // Wrapper Sprite sobre uma textura já pronta (cache ou
        // recém-rasterizada). HideAndDontSave desde o nascimento,
        // pelo mesmo motivo da textura.
        private static Sprite CreateSprite(Texture2D tex)
        {
            // FullRect (não o Tight padrão): a malha Tight analisa o
            // alfa e recorta o quad pelo contorno, podendo cortar a
            // franja AA que os mips usam na redução a tamanho de
            // slot — e aqui a textura já é não-legível
            // (Apply(true, true) no Build; no reuso, idem), então
            // essa análise nem tem pixels de CPU p/ ler. Sem physics
            // shape de fallback: ícone de UI nunca colide, e gerá-la
            // só custaria trabalho/alocação no caminho frio. O quad
            // cheio amostra a textura inteira, com o mesmo
            // enquadramento (rect/pivô/PPU iguais aos do padrão;
            // extrude e borda zero, idem).
            // sprite nasce null e o Create fica dentro do try, pelo
            // mesmo motivo da textura no Build.
            Sprite sprite = null;
            try
            {
                sprite = Sprite.Create(tex, new Rect(0f, 0f, TextureSize, TextureSize),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                    Vector4.zero, false);
                // Sprite.Create pode devolver null (ex.: textura
                // inválida): sem esta guarda, o null viraria NRE
                // repetido a cada acesso (a textura já está
                // cacheada) mascarando a causa. Lançar aqui mantém
                // s_Sprite null; o chamador mantém a textura p/ um
                // retry e a evicta na segunda falha consecutiva.
                if (sprite == null)
                    throw new System.InvalidOperationException(
                        "Sprite.Create devolveu null p/ textura do ícone do punho.");
                sprite.hideFlags = HideFlags.HideAndDontSave;
                sprite.name = "FistIcon";
            }
            catch
            {
                // Sem sprite órfão HideAndDontSave se criar/nomear/
                // marcar falhar (DestroyCached ignora null/fake-null).
                DestroyCached(sprite);
                throw;
            }
            return sprite;
        }

        /// <summary>
        /// Silhueta larga do punho de frente: dorso da mão + 4 nós dos
        /// dedos (indicador, médio mais alto, anelar, mindinho
        /// menor/mais baixo), base afinada nos cantos inferiores.
        /// </summary>
        private static float Silhouette(float x, float y)
        {
            float hand = RoundedRect(x, y, 0.50f, 0.44f, 0.425f, 0.335f, 0.15f);
            float knuckles = Mathf.Min(
                Mathf.Min(Circle(x, y, 0.205f, 0.765f, 0.128f),
                          Circle(x, y, 0.405f, 0.795f, 0.135f)),
                Mathf.Min(Circle(x, y, 0.600f, 0.785f, 0.132f),
                          Circle(x, y, 0.785f, 0.745f, 0.118f)));

            float d = Mathf.Min(hand, knuckles);
            // Afina a base (pulso) dos dois lados.
            d = Mathf.Max(d, -Circle(x, y, -0.06f, 0.07f, 0.20f));
            d = Mathf.Max(d, -Circle(x, y, 1.06f, 0.07f, 0.20f));
            return d;
        }

        /// <summary>
        /// Sulcos transparentes recortados na silhueta (faixas de
        /// meia-largura <see cref="GrooveHalfWidth"/> em volta de cada
        /// traço; negativo = dentro do sulco).
        /// </summary>
        private static float Grooves(float x, float y)
        {
            // Separações entre os dedos, do topo até a dobra.
            float separations = Mathf.Min(
                Segment(x, y, 0.305f, 0.875f, 0.305f, 0.635f),
                Mathf.Min(Segment(x, y, 0.502f, 0.900f, 0.502f, 0.625f),
                          Segment(x, y, 0.695f, 0.880f, 0.695f, 0.635f)));

            // Arco da dobra dos dedos.
            float curl = Arc(x, y, 0.115f, 0.885f, 0.625f, 0.560f);

            // Polegar atravessado na frente: contorno da cápsula
            // diagonal (começa fora da silhueta, à esquerda, e a ponta
            // arredondada fica no centro da mão).
            float thumb = Mathf.Abs(Capsule(x, y, 0.02f, 0.315f, 0.565f, 0.485f, 0.105f));

            float d = Mathf.Min(separations, Mathf.Min(curl, thumb));
            return d - GrooveHalfWidth;
        }

        // ------------------------------------------------------------------ SDF

        private static float Circle(float x, float y, float cx, float cy, float r)
        {
            float dx = x - cx, dy = y - cy;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        private static float RoundedRect(float x, float y, float cx, float cy,
            float halfW, float halfH, float radius)
        {
            float qx = Mathf.Abs(x - cx) - (halfW - radius);
            float qy = Mathf.Abs(y - cy) - (halfH - radius);
            float ax = Mathf.Max(qx, 0f), ay = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ax * ax + ay * ay)
                   + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        /// <summary>Distância ao segmento (linha de centro, sem espessura).</summary>
        private static float Segment(float x, float y,
            float ax, float ay, float bx, float by)
        {
            float px = x - ax, py = y - ay;
            float dx = bx - ax, dy = by - ay;
            float t = Mathf.Clamp01((px * dx + py * dy) / (dx * dx + dy * dy));
            float ex = px - dx * t, ey = py - dy * t;
            return Mathf.Sqrt(ex * ex + ey * ey);
        }

        private static float Capsule(float x, float y,
            float ax, float ay, float bx, float by, float r)
        {
            return Segment(x, y, ax, ay, bx, by) - r;
        }

        /// <summary>
        /// Arco raso (parábola) de (x0, yEnd) a (x1, yEnd) passando por
        /// yMid no centro, aproximado por 10 segmentos — distância à
        /// linha de centro.
        /// </summary>
        private static float Arc(float x, float y,
            float x0, float x1, float yEnd, float yMid)
        {
            const int steps = 10;
            float d = float.MaxValue;
            float prevX = x0, prevY = yEnd;
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps;
                float px = x0 + (x1 - x0) * t;
                float u = 2f * t - 1f;
                float py = yMid + (yEnd - yMid) * u * u;
                d = Mathf.Min(d, Segment(x, y, prevX, prevY, px, py));
                prevX = px;
                prevY = py;
            }
            return d;
        }
    }
}
