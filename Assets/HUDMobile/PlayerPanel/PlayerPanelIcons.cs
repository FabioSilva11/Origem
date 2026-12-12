using System.Collections.Generic;
using UnityEngine;

namespace Origem.HudMobile.PlayerPanel
{
    /// <summary>
    /// Ícones procedurais da Frente 1 (sem assets externos), no estilo da referência:
    /// silhueta de perfil clara sobre círculo escuro e engrenagem sólida branca
    /// sobre quadrado arredondado escuro.
    /// Gerados uma vez e cacheados; tingir via Image.color se necessário.
    /// Textura e sprite nascem com HideAndDontSave (que inclui
    /// DontUnloadUnusedAsset): sobrevivem a rebuild do HUD, troca de cena e
    /// Resources.UnloadUnusedAssets mesmo sem nenhum Image referenciando-os
    /// no intervalo, então o getter só regenera se o par estiver quebrado
    /// (ver GetOrCreate) — zero alocação por rebuild depois da primeira
    /// leitura. Todas têm mipmaps + trilinear:
    /// são exibidas bem menores que a textura (48/33 px contra 128/192 px)
    /// e, sem mip, a amostragem bilinear pontual serrilha as bordas. Um
    /// mipMapBias negativo moderado (ver CreateTexture) compensa o borrão
    /// extra do trilinear em nível fracionário, mantendo dentes/anel/borda
    /// legíveis no tamanho pequeno sem voltar ao serrilhado sem mip.
    /// Somente thread principal, como toda a API do Unity usada aqui
    /// (Texture2D/Sprite.Create/Destroy lançam fora dela — um lock não
    /// tornaria a geração thread-safe, só esconderia o uso errado);
    /// reentrância na mesma thread é tratada em GetOrCreate.
    /// </summary>
    internal static class PlayerPanelIcons
    {
        // Sprite E textura cacheados em campos próprios: validar só via
        // sprite.texture não alcança a textura se o sprite for destruído
        // primeiro (tocar .texture num fake-null lança
        // MissingReferenceException) e ela vazaria para sempre, pois
        // HideAndDontSave nunca é recolhido pelo UnloadUnusedAssets.
        // Invariante: os dois campos de um par só são atribuídos juntos,
        // no sucesso da geração — GetOrCreate recebe sprite e textura em
        // locais (Make* devolve a textura via out) e só então grava os
        // campos; gravar a textura direto no campo via out a exporia
        // antes do sprite existir. DestroyStale anula os dois antes de
        // destruir/regenerar — falha em qualquer ponto deixa o par
        // (null, null), nunca um par cruzado/obsoleto.
        private static Sprite s_Avatar;
        private static Texture2D s_AvatarTexture;
        private static Sprite s_Gear;
        private static Texture2D s_GearTexture;
        private static Sprite s_GearButton;
        private static Texture2D s_GearButtonTexture;

        // Objetos cujo Destroy lançou: sem esta fila eles ficariam
        // inalcançáveis (campos já anulados / locais já perdidos no
        // catch) e vazariam HideAndDontSave para sempre. A lista, uma
        // vez criada, nunca é descartada (ver RetryPendingDestroy):
        // vazia é Count == 0, e o caminho quente paga só os testes de
        // null/Count por leitura. RetryPendingDestroy tenta de novo a
        // cada leitura de ícone e descarta quem morreu no intervalo
        // (fake-null).
        private static List<Object> s_PendingDestroy;
        private static bool s_RetryingPending;

        private delegate Sprite Maker(out Texture2D texture);

        // Delegates cacheados em campos: converter o grupo de métodos a
        // cada leitura alocaria um delegate por rebuild (newobj no IL),
        // quebrando o zero-alocação do caminho quente.
        private static readonly Maker s_MakeAvatar = MakeAvatar;
        private static readonly Maker s_MakeGear = MakeGear;
        private static readonly Maker s_MakeGearButton = MakeGearButton;

        /// <summary>Círculo de perfil com silhueta (cabeça + ombros), como na referência.</summary>
        public static Sprite Avatar =>
            GetOrCreate(ref s_Avatar, ref s_AvatarTexture, s_MakeAvatar);

        /// <summary>
        /// Engrenagem de 8 dentes (polimento 4), exibida numa caixa de 33 px
        /// dentro do botão de 48 px, branca pura sobre o quadrado escuro.
        /// Na captura 4 ela lia como flor/rosquinha: a causa era
        /// Mathf.SmoothStep(0,55, 0,85, t), que no Unity INTERPOLA de 0,55 a
        /// 0,85 (não é o smoothstep de bordas do GLSL) — o raio externo real
        /// variava só de 0,87 (vale, ~14,4 px) a 0,94 (ponta, ~15,6 px), ou
        /// seja, dente de ~1,2 px, e não os ~4 px da simulação anterior
        /// (soma de alfa simulada com a semântica real: ~665 px, contra 656 px
        /// claros medidos na captura hud-real-4). Agora o dente é um trapézio
        /// angular explícito (ver MakeGear): ponta a ~16,2 px, vale a ~11,2 px
        /// (dente sobressai ~5 px), furo de ~16,5 px de diâmetro com o ponto
        /// central de ~5 px da referência. Simulação a 33 px sobre o quadrado
        /// escuro (alfa 0,60) composto sobre fundo claro da captura, quase
        /// branco, céu da referência e fundo escuro: lê "engrenagem" nos
        /// quatro, lado a lado com a forma anterior e com a referência.
        /// </summary>
        public static Sprite Gear =>
            GetOrCreate(ref s_Gear, ref s_GearTexture, s_MakeGear);

        /// <summary>
        /// Fundo do botão da engrenagem: quadrado arredondado (raio ~13 px na caixa
        /// de 48 px, medido na referência x356–403/y35–83) com o mesmo padrão dos
        /// painéis — preenchimento branco alfa 1 + borda fina alfa 0,55, para tingir
        /// com HudTheme.Panel. NÃO usar HudTheme.RoundedPanel aqui: o 9-slice dele
        /// tem fatias de 30 px e, comprimido numa caixa de 48 px, o raio de canto
        /// (26 px) vira um disco circular (captura hud-integracao-2). Este sprite é
        /// simples (sem fatias), então a forma se mantém em qualquer tamanho.
        /// O preenchimento alfa 1 faz o alfa efetivo ser o da tinta aplicada
        /// (PlayerPanelModule.GearButtonColor, alfa 0,60 — mais forte que os
        /// 0,38 do painel porque, no espaço Linear, 0,38 sobre o fundo claro da
        /// captura 3 deixava o quadrado quase invisível e a engrenagem branca
        /// sem contraste; ver o comentário da constante).
        /// </summary>
        public static Sprite GearButton =>
            GetOrCreate(ref s_GearButton, ref s_GearButtonTexture, s_MakeGearButton);

        /// <summary>
        /// Cache válido só com sprite E textura vivos (fake-null do Unity:
        /// o != sobrecarregado detecta objeto destruído com referência
        /// managed ainda presente, ex.: Destroy externo de um dos dois ou
        /// saída do play mode sem domain reload). Par quebrado: destrói o
        /// sobrevivente antes de regenerar — sem isto ele vazaria para
        /// sempre, pois HideAndDontSave inclui DontUnloadUnusedAsset e
        /// nada mais o referencia depois da troca dos campos. Fora do
        /// caminho quente: com o par vivo e a fila de pendentes vazia,
        /// a leitura só faz os testes de fake-null e o de fila — sem
        /// tocar sprite.texture (chamada nativa por rebuild) e sem
        /// alocação (delegates Maker cacheados em campos).
        /// O loop fecha a reentrância na mesma thread: se algo reler o
        /// getter durante a destruição ou a geração (callback de Destroy
        /// imediato, por exemplo), a leitura interna gera e grava um par
        /// válido nos campos — sem as reconferências, esta leitura
        /// externa sobrescreveria os campos com o par dela e o par
        /// interno vazaria HideAndDontSave ao sair do Image que o
        /// recebeu. Com elas, quem perde a corrida destrói o próprio par
        /// e devolve o que já está no cache; se a geração externa lançar
        /// mas o cache tiver ficado válido pela leitura interna, devolve
        /// o cache (logando o erro) em vez de propagar.
        /// </summary>
        private static Sprite GetOrCreate(
            ref Sprite sprite, ref Texture2D texture, Maker make)
        {
            while (true)
            {
                var pending = s_PendingDestroy;
                if (pending != null && pending.Count != 0)
                    RetryPendingDestroy();
                if (sprite != null && texture != null) return sprite;
                // Fora do hit (só com o par quebrado/ausente): reserva a
                // fila antes de qualquer Destroy desta regeneração, para
                // enfileirar uma falha não precisar alocar — ver
                // EnsurePendingDestroyReserve.
                EnsurePendingDestroyReserve();
                DestroyStale(ref sprite, ref texture);
                if (sprite != null && texture != null) return sprite;
                Sprite newSprite;
                Texture2D newTexture;
                try
                {
                    newSprite = make(out newTexture);
                }
                catch (System.Exception error)
                {
                    if (sprite == null || texture == null) throw;
                    LogExceptionSafe(error);
                    // Não devolver sprite direto: o log roda código do
                    // usuário (ILogHandler customizado) depois da
                    // conferência acima, e ele pode quebrar o par nesse
                    // intervalo (destruir o sprite do cache num teardown/
                    // rebuild disparado pelo handler) — o chamador
                    // receberia um fake-null com a textura sobrevivente
                    // ainda no campo. É o único ponto de reentrância que
                    // não reconferia; os demais (topo do loop, pós-
                    // DestroyStale, pós-make) revalidam. Voltar ao topo:
                    // par intacto é devolvido sem relogar, par quebrado
                    // tem o sobrevivente destruído e é regenerado (se a
                    // regeneração lançar, esse erro propaga — o primeiro
                    // já foi logado). Sem loop infinito: sem o handler
                    // mexer no par, o topo devolve o cache de imediato.
                    continue;
                }
                if (sprite == null && texture == null)
                {
                    sprite = newSprite;
                    texture = newTexture;
                    return newSprite;
                }
                DestroyPair(newSprite, newTexture);
            }
        }

        /// <summary>
        /// Os campos são anulados ANTES de destruir (referências guardadas
        /// em locais): se algo reler o getter de forma reentrante durante
        /// a destruição, o cache já está (null, null) em vez de reapontar
        /// para o par velho, e GetOrCreate reconfere os campos ao voltar.
        /// Nunca lança: Destroy que falha vai para a fila de pendentes
        /// (ver DestroyOrQueue) em vez de abortar a regeneração e deixar
        /// o sobrevivente inalcançável.
        /// </summary>
        private static void DestroyStale(ref Sprite sprite, ref Texture2D texture)
        {
            var oldSprite = sprite;
            var oldTexture = texture;
            sprite = null;
            texture = null;
            DestroyPair(oldSprite, oldTexture);
        }

        /// <summary>
        /// Destrói os dois membros vivos do par (sprite antes da textura
        /// que ele referencia), tentando o segundo mesmo se o primeiro
        /// Destroy lançar, e sem um mascarar o erro do outro. Fake-null
        /// é pulado: Destroy num objeto já destruído só loga erro.
        /// Nunca lança — ver DestroyOrQueue.
        /// </summary>
        private static void DestroyPair(Sprite sprite, Texture2D texture)
        {
            DestroyOrQueue(sprite);
            DestroyOrQueue(texture);
        }

        /// <summary>
        /// Destroy que lança não pode perder o objeto: nos chamadores os
        /// campos já foram anulados ou os locais já estão no catch, então
        /// propagar vazaria o HideAndDontSave para sempre e, nos catch
        /// de geração, ainda mascararia o erro original. Em vez disso o
        /// objeto entra na fila de pendentes (erro logado uma vez, aqui)
        /// e RetryPendingDestroy tenta de novo nas próximas leituras.
        /// O "nunca lança" vale também para o próprio catch: enfileirar
        /// aloca (List nova/crescimento — pode lançar OOM) e
        /// Debug.LogException pode lançar se o ILogHandler customizado
        /// lançar; sem as versões Safe, essa segunda exceção abortava
        /// DestroyPair antes do outro membro (que vazava, com os campos
        /// já anulados) e mascarava o erro original nos catch de
        /// CreateTexture/Finish.
        /// </summary>
        private static void DestroyOrQueue(Object obj)
        {
            if (obj == null) return;
            try
            {
                DestroyObject(obj);
            }
            catch (System.Exception error)
            {
                QueuePendingDestroySafe(obj);
                LogExceptionSafe(error);
            }
        }

        // Capacidade reservada cobre os 3 pares cacheados + um par em
        // geração com folga: dentro dela, Add não aloca nem lança OOM.
        private const int PendingDestroyReserve = 8;

        /// <summary>
        /// Cria a fila com capacidade reservada no caminho de miss,
        /// antes de destruir/gerar: sem isto, o primeiro enfileiramento
        /// alocaria lista + array justamente no catch de um Destroy que
        /// já falhou, e um OOM aí orfanaria o objeto. Falhar aqui não
        /// pode abortar a regeneração — QueuePendingDestroy tenta criar
        /// de novo ao enfileirar, e só então um OOM pode vazar o objeto.
        /// Nunca chamada no hit: com o par vivo, GetOrCreate retorna
        /// antes, e a fila já existente custa só o teste de null.
        /// </summary>
        private static void EnsurePendingDestroyReserve()
        {
            if (s_PendingDestroy != null) return;
            try
            {
                s_PendingDestroy = new List<Object>(PendingDestroyReserve);
            }
            catch { /* ver acima */ }
        }

        private static void QueuePendingDestroy(Object obj)
        {
            if (s_PendingDestroy == null)
                s_PendingDestroy = new List<Object>(PendingDestroyReserve);
            s_PendingDestroy.Add(obj);
        }

        /// <summary>
        /// Enfileirar sem lançar: dentro da capacidade reservada o Add
        /// não aloca; se mesmo assim a alocação falhar (fila ainda não
        /// reservada ou crescendo além da reserva, sob OOM), não há
        /// onde guardar o objeto sem alocar — engolir preserva o
        /// invariante dos chamadores (o outro membro do par ainda é
        /// tentado, o erro original não é mascarado); esse objeto pode
        /// vazar, mas só sob OOM, quando a alternativa vazaria o par.
        /// </summary>
        private static void QueuePendingDestroySafe(Object obj)
        {
            try { QueuePendingDestroy(obj); }
            catch { /* ver acima */ }
        }

        /// <summary>
        /// Logar sem lançar (ILogHandler customizado pode lançar): o
        /// log é diagnóstico, nunca pode abortar destruição/regeneração
        /// nem mascarar o erro que ele estava reportando.
        /// </summary>
        private static void LogExceptionSafe(System.Exception error)
        {
            try { Debug.LogException(error); }
            catch { /* ver acima */ }
        }

        /// <summary>
        /// Nova tentativa nos pendentes, a cada leitura de ícone enquanto
        /// a fila não esvazia. Nunca lança e não reloga (o erro já foi
        /// logado ao enfileirar): quem continua falhando permanece na
        /// fila, quem morreu no intervalo (fake-null: unload, saída do
        /// play) é descartado. A guarda anti-reentrância impede recursão
        /// se um Destroy reler um getter: a leitura interna pula o retry
        /// e esta passada continua dona da fila.
        /// Compactação in-place, sem descartar a lista: a versão anterior
        /// anulava o campo e reenfileirava quem falhava, alocando lista
        /// + array novos a cada leitura com pendentes (alocação no hit)
        /// — e, se essa alocação desse OOM, o QueuePendingDestroySafe
        /// engolia e orfanava para sempre um objeto que já estava seguro
        /// na fila. Aqui, quem falha é regravado num slot já lido
        /// (write &lt;= i: nunca sobrescreve um pendente ainda não
        /// tentado), sem alocar e sem poder lançar OOM. Objetos
        /// enfileirados de forma reentrante durante a passada (callback
        /// de Destroy/log lendo um getter e falhando ao destruir outro
        /// par) são anexados após o trecho original e preservados pela
        /// cauda deslocada no fim — tentados só na próxima leitura, sem
        /// loop nesta. Se algo inesperado escapar do laço, a lista fica
        /// sem truncar, com no máximo duplicatas de quem já foi
        /// compactado: a próxima passada descarta fake-nulls e retenta
        /// o resto, sem orfanar ninguém.
        /// </summary>
        private static void RetryPendingDestroy()
        {
            if (s_RetryingPending) return;
            var pending = s_PendingDestroy;
            if (pending == null || pending.Count == 0) return;
            s_RetryingPending = true;
            try
            {
                int count = pending.Count;
                int write = 0;
                for (int i = 0; i < count; i++)
                {
                    var obj = pending[i];
                    if (obj == null) continue;
                    try
                    {
                        DestroyObject(obj);
                    }
                    catch
                    {
                        pending[write++] = obj;
                    }
                }
                // Cauda anexada reentramente durante a passada: desloca
                // para logo após os sobreviventes e trunca o resto.
                // Nenhum código do usuário roda aqui (só atribuições e
                // o RemoveRange), então a fila não muda neste trecho.
                for (int i = count; i < pending.Count; i++)
                    pending[write++] = pending[i];
                if (write < pending.Count)
                    pending.RemoveRange(write, pending.Count - write);
            }
            finally
            {
                s_RetryingPending = false;
            }
        }

        /// <summary>
        /// Destroy adiado em play (um Image do rebuild anterior pode ainda
        /// referenciar o sprite velho até ser reassinalado no mesmo
        /// rebuild) e DestroyImmediate fora de play, onde Destroy só loga
        /// erro e não destrói — mesma convenção de ActionButtonIcons.
        /// </summary>
        private static void DestroyObject(Object obj)
        {
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }

        private static Sprite MakeAvatar(out Texture2D texture)
        {
            const int size = 128;
            texture = null;
            var bg = new Color(0.13f, 0.17f, 0.23f, 0.92f);       // círculo escuro azul-acinzentado
            var rim = new Color(1f, 1f, 1f, 0.30f);               // contorno fino discreto
            var silhouette = new Color(0.80f, 0.84f, 0.90f, 1f);  // silhueta cinza-clara
            // Cor RGB exatamente na borda externa (rimT=1 ⇒ Lerp 0,8):
            // é ela que o fundo transparente carrega (ver abaixo).
            var edge = Color.Lerp(bg, rim, 0.8f);

            // px preenchido antes de a textura nascer: se a alocação ou o
            // loop falhar, nenhuma textura HideAndDontSave existe para
            // vazar (idem nos Make*; o loop não usa a textura).
            var px = new Color32[size * size];
            float half = size / 2f;

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Coordenadas normalizadas -1..1 (y para cima)
                float nx = (x + 0.5f - half) / half;
                float ny = (y + 0.5f - half) / half;
                float dist = Mathf.Sqrt(nx * nx + ny * ny);

                // Círculo externo (raio 0.98) com suavização de ~1px
                float outerAlpha = Mathf.Clamp01(0.5f + (0.98f - dist) * half);
                if (outerAlpha <= 0f)
                {
                    // RGB = cor da borda com alfa 0 (não Color.clear nem
                    // branco puro): na geração dos mips o Unity mistura
                    // RGBA direto (sem ponderar pelo alfa), então preto
                    // sangraria um halo escuro e branco puro um halo claro
                    // mais forte que o anel real; a cor da borda faz a
                    // média do mip cair sobre a própria borda ao reduzir
                    // aos 48 px de exibição.
                    px[y * size + x] = new Color(edge.r, edge.g, edge.b, 0f);
                    continue;
                }

                Color c = bg;
                // Anel fino na borda
                float rimT = Mathf.Clamp01((dist - 0.93f) / 0.05f);
                c = Color.Lerp(c, rim, rimT * 0.8f);

                // Cabeça: círculo centrado em (0, 0.22), raio 0.30
                float headDist = Mathf.Sqrt(nx * nx + (ny - 0.22f) * (ny - 0.22f));
                float headAlpha = Mathf.Clamp01(0.5f + (0.30f - headDist) * half);

                // Ombros: elipse centrada em (0, -0.58), raios (0.54, 0.44)
                float ex = nx / 0.54f;
                float ey = (ny + 0.58f) / 0.44f;
                float ellipse = Mathf.Sqrt(ex * ex + ey * ey);
                float shoulderAlpha = Mathf.Clamp01(0.5f + (1f - ellipse) * 0.44f * half);

                float silAlpha = Mathf.Max(headAlpha, shoulderAlpha);
                c = Color.Lerp(c, silhouette, silAlpha);
                c.a = outerAlpha * Mathf.Max(bg.a, silAlpha);
                px[y * size + x] = c;
            }

            var tex = CreateTexture(size, "Origem.PlayerPanel.Avatar", -0.25f);
            var sprite = Finish(tex, px, size, "Origem.PlayerPanel.Avatar");
            texture = tex;
            return sprite;
        }

        private static Sprite MakeGear(out Texture2D texture)
        {
            const int size = 192;
            texture = null;
            // Mipmaps + trilinear (CreateTexture, após o loop): a textura
            // de 192 px é exibida a 33 px (redução de ~5,8×); sem mip, a
            // amostragem bilinear pontual deixa as bordas dos dentes
            // serrilhadas/dependentes da fase de subpixel.
            var px = new Color32[size * size];
            float half = size / 2f;

            // Geometria (raios normalizados, 1 = metade da caixa de 33 px):
            // ponta 0,98 (~16,2 px), vale 0,68 (~11,2 px) — dente sobressai
            // ~5 px, contra ~1,2 px reais da versão da captura 4 (ver Gear).
            // Furo 0,50 (diâmetro ~16,5 px): na referência o furo mede
            // ~15,5 px num desenho de ~26 px (razão 0,60 do diâmetro externo;
            // escalado para esta caixa seriam ~19 px), mas com o vale fundo o
            // anel entre furo e vale ficaria com ~1,6 px e quebraria a 33 px;
            // 0,50 mantém o anel com ~3 px (vale − furo) e o furo bem aberto.
            // Ponto central 0,15 (diâmetro ~5 px), como na referência
            // (~4 px em 26 px, mesma razão). Dente trapezoidal: topo plano
            // até ±7,5° do centro do dente (arco de ~4,2 px na ponta),
            // flanco até ±12,5° (base de ~4,9 px no vale), vale plano no
            // restante do período de 45°.
            const float tipRadius = 0.98f;
            const float valleyRadius = 0.68f;
            const float holeRadius = 0.50f;
            const float dotRadius = 0.15f;
            float toothTopHalfAngle = 7.5f * Mathf.Deg2Rad;
            float toothBaseHalfAngle = 12.5f * Mathf.Deg2Rad;
            float toothPeriod = Mathf.PI / 4f; // 8 dentes: eixos e diagonais

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f - half) / half;
                float ny = (y + 0.5f - half) / half;
                float dist = Mathf.Sqrt(nx * nx + ny * ny);
                float angle = Mathf.Atan2(ny, nx);

                // Distância angular ao centro do dente mais próximo (0..22,5°).
                float inPeriod = Mathf.Repeat(angle, toothPeriod);
                float toTooth = Mathf.Min(inPeriod, toothPeriod - inPeriod);
                float tooth = 1f - SmoothStep01(
                    toothTopHalfAngle, toothBaseHalfAngle, toTooth);
                float rOut = Mathf.Lerp(valleyRadius, tipRadius, tooth);
                float outerAlpha = Mathf.Clamp01(0.5f + (rOut - dist) * half);

                // Furo central + ponto no meio (ver geometria acima): o furo
                // mostra o quadrado escuro atrás e separa os dentes do centro,
                // que é o que faz a silhueta ler como engrenagem a 33 px.
                float holeAlpha = Mathf.Clamp01(0.5f + (dist - holeRadius) * half);
                float dotAlpha = Mathf.Clamp01(0.5f + (dotRadius - dist) * half);

                float a = Mathf.Max(outerAlpha * holeAlpha, dotAlpha);
                // RGB branco mesmo com alfa 0: sem sangramento escuro nos mips.
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }

            var tex = CreateTexture(size, "Origem.PlayerPanel.Gear", -0.5f);
            var sprite = Finish(tex, px, size, "Origem.PlayerPanel.Gear");
            texture = tex;
            return sprite;
        }

        /// <summary>
        /// Smoothstep de bordas (semântica GLSL): 0 abaixo de
        /// <paramref name="edge0"/>, 1 acima de <paramref name="edge1"/>,
        /// transição suave entre elas. NÃO usar Mathf.SmoothStep para isto:
        /// no Unity ele interpola entre os dois primeiros argumentos pelo
        /// terceiro (SmoothStep(0,55, 0,85, t) devolve 0,55..0,85, nunca
        /// 0..1) — foi essa troca que achatou os dentes na captura 4.
        /// </summary>
        private static float SmoothStep01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Quadrado arredondado tingível (preenchimento branco alfa 1, borda fina
        /// alfa 0,55 — mesmo padrão de HudTheme.RoundedPanel, sem 9-slice).
        /// Raio de canto de 27% do lado (~13 px na caixa de 48 px da referência)
        /// e borda de ~1,5 px nessa caixa.
        /// </summary>
        private static Sprite MakeGearButton(out Texture2D texture)
        {
            const int size = 192;
            texture = null;
            var px = new Color32[size * size];
            float half = size / 2f;
            float radius = size * 0.27f;
            float border = size * 0.031f; // ~1,5 px quando exibido a 48 px

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // SDF do retângulo arredondado (negativo dentro, em px da textura)
                float qx = Mathf.Abs(x + 0.5f - half) - (half - radius);
                float qy = Mathf.Abs(y + 0.5f - half) - (half - radius);
                float ax = Mathf.Max(qx, 0f), ay = Mathf.Max(qy, 0f);
                float d = Mathf.Sqrt(ax * ax + ay * ay)
                          + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;

                // Borda fina na faixa externa, preenchimento cheio no resto —
                // o alfa 1 do preenchimento faz o alfa efetivo ser o da tinta
                // aplicada (ver GearButton). Transição borda→preenchimento
                // suavizada em ~1 px da textura (antes era um degrau seco,
                // que a redução a 48 px transformava em linha dura/serrilhada).
                // RGB branco em toda parte: sem sangramento escuro nos mips.
                float fillT = Mathf.Clamp01(0.5f + (-border - d));
                var c = new Color(1f, 1f, 1f, Mathf.Lerp(0.55f, 1f, fillT));
                c.a *= Mathf.Clamp01(0.5f - d); // suavização de ~1 px da textura
                px[y * size + x] = c;
            }

            var tex = CreateTexture(size, "Origem.PlayerPanel.GearButton", -0.25f);
            var sprite = Finish(tex, px, size, "Origem.PlayerPanel.GearButton");
            texture = tex;
            return sprite;
        }

        /// <summary>
        /// Textura de ícone: mipmaps para a redução ao tamanho de exibição,
        /// trilinear, clamp e HideAndDontSave desde o nascimento — sem isto,
        /// um UnloadUnusedAssets entre dois rebuilds (quando nenhum Image
        /// referencia o sprite) destruía textura/sprite e o getter gerava
        /// tudo de novo na leitura seguinte. Aniso 4 cobre a personalização
        /// do HUD redimensionar o elemento com escala x≠y (footprint
        /// alongado borraria os dentes num eixo só); de frente e em escala
        /// uniforme ele não muda nada, e são só 3 texturas minúsculas.
        /// mipMapBias negativo desloca a amostragem para o mip mais nítido:
        /// nos tamanhos de exibição o nível ideal é fracionário (avatar
        /// 128→48 px ≈ mip 1,4; engrenagem 192→33 px ≈ mip 2,5) e o
        /// trilinear mistura dois mips, borrando dentes/anel/borda finos
        /// justamente onde a legibilidade é apertada. −0,5 na engrenagem
        /// (menor exibição, traço mais fino) e −0,25 nos demais recuperam
        /// contraste mantendo a cadeia de mips — sem voltar ao serrilhado
        /// da amostragem sem mip; se o HUD for muito reduzido na
        /// personalização pode surgir leve cintilação em escala animada.
        /// linear:false explícito: as cores são autoradas em sRGB, então a
        /// textura deve ser amostrada como sRGB mesmo em projeto Linear.
        /// </summary>
        private static Texture2D CreateTexture(int size, string name, float mipBias)
        {
            // Sem object initializer: se um setter lançar, a referência
            // local já existe e o catch destrói a textura — com
            // initializer ela só seria atribuída no fim e vazaria
            // HideAndDontSave. Entre o construtor e o hideFlags nada roda
            // (mesma thread, síncrono), então nenhum
            // UnloadUnusedAssets pode recolhê-la nesse intervalo.
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false);
            try
            {
                // hideFlags primeiro: a textura já nasce protegida do
                // UnloadUnusedAssets antes de qualquer outro setter poder
                // lançar (o catch destrói de qualquer forma, mas sem
                // depender de o Destroy adiado vencer um unload).
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.name = name;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Trilinear;
                tex.anisoLevel = 4;
                tex.mipMapBias = mipBias;
                return tex;
            }
            catch
            {
                // DestroyOrQueue nunca lança: o erro original propaga sem
                // máscara e, se o Destroy falhar, a textura fica na fila
                // de pendentes em vez de vazar inalcançável.
                DestroyOrQueue(tex);
                throw;
            }
        }

        /// <summary>
        /// Sobe os pixels gerando os mips e libera a cópia de CPU
        /// (makeNoLongerReadable — ninguém lê estes pixels depois), e cria o
        /// sprite também HideAndDontSave, para o par sobreviver junto a
        /// rebuild/UnloadUnusedAssets e ser reutilizado sem nova alocação.
        /// FullRect (não o Tight padrão): o contorno Tight é traçado sobre
        /// os pixels opacos e pode recortar a franja semitransparente de AA
        /// (anel do avatar, borda do quadrado, pontas dos dentes) — justo o
        /// que mantém a forma legível a 33/48 px; no Image Simple o quad
        /// cheio é também o mesh mais barato. Sem fallback physics shape:
        /// ícone de UI nunca colide, gerar o shape seria alocação à toa.
        /// </summary>
        private static Sprite Finish(Texture2D tex, Color32[] px, int size, string name)
        {
            // Falha aqui (upload, Sprite.Create nulo/lançando, setter)
            // destrói o que já nasceu: sem o catch, a textura
            // HideAndDontSave vazava e cada retry do getter vazava outra,
            // com o cache apontando para o par velho quebrado.
            Sprite sprite = null;
            try
            {
                tex.SetPixels32(px);
                tex.Apply(true, true);
                sprite = Sprite.Create(
                    tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f,
                    0, SpriteMeshType.FullRect, Vector4.zero, false);
                if (sprite == null)
                    throw new System.InvalidOperationException(
                        "Sprite.Create retornou null para " + name);
                // hideFlags antes do name, como em CreateTexture.
                sprite.hideFlags = HideFlags.HideAndDontSave;
                sprite.name = name;
                return sprite;
            }
            catch
            {
                // DestroyPair tenta os dois e nunca lança: se destruir o
                // sprite falhar, a textura ainda é destruída (e vice-versa),
                // quem falhou fica na fila de pendentes em vez de vazar, e
                // o erro original propaga sem máscara.
                DestroyPair(sprite, tex);
                throw;
            }
        }
    }
}
