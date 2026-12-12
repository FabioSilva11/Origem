using UnityEngine;

namespace Origem.HudMobile.Joystick
{
    /// <summary>
    /// Sprites procedurais do joystick (sem assets externos), no estilo do
    /// HudTheme: fundos escuros semitransparentes, contorno fino cinza-claro,
    /// ícones brancos, sem neon/brilho. As cores vão "assadas" no sprite
    /// porque preenchimento e contorno têm cores/opacidades diferentes
    /// (o Image.color só multiplica); o tingimento continua disponível para
    /// o feedback de pressionado.
    /// </summary>
    public static class JoystickSprites
    {
        // Cache vitalício (HideAndDontSave na textura e no sprite, ver
        // NewTexture/FinishCachedSprite): cada sprite é gerado uma vez e o
        // rebuild do HUD só relê o campo — sem alocar textura/sprite/buffer.
        // Sprite e textura são cacheados como PAR, em campos próprios: o
        // teste "== null" da Unity nos dois pega fake-null de qualquer um
        // (nunca trocar por ??=, que ignora fake-null). Testar só o sprite
        // devolveria sprite sem textura se ela fosse destruída, e regenerar
        // sem a referência da textura vazaria a textura órfã
        // HideAndDontSave (UnloadUnusedAssets nunca a reclama) a cada
        // destruição do sprite.
        private static Sprite s_Base, s_Knob, s_Chevron;
        private static Texture2D s_BaseTex, s_KnobTex, s_ChevronTex;

        // Sobrevivente cuja destruição falhou (Destroy lançou) fica
        // registrado aqui p/ o próximo acesso destruir de novo, em vez de
        // dropar a última referência e vazar órfão HideAndDontSave
        // vitalício. Slot próprio, fora do par: quando a falha acontece
        // com reentrância que já cacheou par novo, devolver o sobrevivente
        // aos campos do par sobrescreveria (e vazaria) o par novo — era o
        // resíduo aceito dos três caminhos de falha do Ensure. Pendente
        // não é par devolvível, é fila de destruição: sprite e textura
        // ocupam o slot independentemente. O hit só ganha dois testes
        // "== null" a mais — sem alocação.
        private static Sprite s_BasePendingSprite, s_KnobPendingSprite, s_ChevronPendingSprite;
        private static Texture2D s_BasePendingTex, s_KnobPendingTex, s_ChevronPendingTex;

        private enum Kind { Base, Knob, Chevron }

#if UNITY_EDITOR
        // Domain reload (recompilação de script; neste projeto o Enter
        // Play não recarrega o domínio, então em jogo o cache é reusado
        // entre sessões) zera os campos estáticos, mas o par
        // HideAndDontSave sobrevive ao reload: sem esta limpeza, cada
        // reload depois do primeiro acesso orfanava os três pares
        // (~0,5 MB de textura com mipmaps) — UnloadUnusedAssets nunca os
        // reclama (DontUnloadUnusedAsset) e o próximo acesso gerava par
        // duplicado por cima do órfão, acumulando até reiniciar o editor.
        // O cctor roda uma vez, antes do primeiro acesso (miss); o hit
        // não aloca nada, e no player este bloco nem existe.
        static JoystickSprites()
        {
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload +=
                DestroyCacheBeforeReload;
        }

        private static void DestroyCacheBeforeReload()
        {
            // Captura e zera os três pares (e os pendentes) ANTES de
            // destruir: reentrância durante um DestroyImmediate não vê par
            // condenado no cache nem tem um eventual par novo zerado por
            // esta limpeza. Mas par/pendente que a reentrância registrar
            // DURANTE a destruição sobreviveria ao reload com os campos
            // zerados pelo domínio — órfão HideAndDontSave igual ao que se
            // quer evitar. Por isso drena em passadas: repete até uma
            // passada não capturar nada vivo. O teto evita travar o reload
            // se cada Destroy gerar acesso novo; estourado o teto, o
            // resíduo é o par da última reentrância (aceito — travar o
            // editor seria dano maior).
            // Não desassina o handler: se o reload não se concretizar, os
            // campos zerados só forçam regeneração no próximo acesso e a
            // limpeza continua armada p/ o reload seguinte.
            for (int pass = 0; pass < 16; pass++)
            {
                Sprite baseSprite = s_Base, knobSprite = s_Knob, chevronSprite = s_Chevron;
                Texture2D baseTex = s_BaseTex, knobTex = s_KnobTex, chevronTex = s_ChevronTex;
                Sprite basePendingSprite = s_BasePendingSprite,
                    knobPendingSprite = s_KnobPendingSprite,
                    chevronPendingSprite = s_ChevronPendingSprite;
                Texture2D basePendingTex = s_BasePendingTex,
                    knobPendingTex = s_KnobPendingTex,
                    chevronPendingTex = s_ChevronPendingTex;
                s_Base = null;
                s_Knob = null;
                s_Chevron = null;
                s_BaseTex = null;
                s_KnobTex = null;
                s_ChevronTex = null;
                s_BasePendingSprite = null;
                s_KnobPendingSprite = null;
                s_ChevronPendingSprite = null;
                s_BasePendingTex = null;
                s_KnobPendingTex = null;
                s_ChevronPendingTex = null;
                if (baseSprite == null && knobSprite == null && chevronSprite == null
                    && baseTex == null && knobTex == null && chevronTex == null
                    && basePendingSprite == null && knobPendingSprite == null
                    && chevronPendingSprite == null
                    && basePendingTex == null && knobPendingTex == null
                    && chevronPendingTex == null)
                    return;
                // DestroyImmediate sempre, nunca o Destroy diferido de
                // jogo: a fila do diferido pode não drenar antes de o
                // domínio morrer, recriando justamente o órfão que se
                // quer evitar.
                DestroyImmediateQuietly(baseSprite);
                DestroyImmediateQuietly(baseTex);
                DestroyImmediateQuietly(knobSprite);
                DestroyImmediateQuietly(knobTex);
                DestroyImmediateQuietly(chevronSprite);
                DestroyImmediateQuietly(chevronTex);
                DestroyImmediateQuietly(basePendingSprite);
                DestroyImmediateQuietly(basePendingTex);
                DestroyImmediateQuietly(knobPendingSprite);
                DestroyImmediateQuietly(knobPendingTex);
                DestroyImmediateQuietly(chevronPendingSprite);
                DestroyImmediateQuietly(chevronPendingTex);
            }
        }

        // Falha ao destruir um objeto não pode abortar o reload do
        // editor nem impedir a limpeza dos demais: engole e segue.
        // O sobrevivente vira órfão (resíduo aceito) — lançar daqui
        // quebraria o pipeline de reload, dano maior que o vazamento.
        private static void DestroyImmediateQuietly(Object obj)
        {
            if (obj == null)
                return;
            try { Object.DestroyImmediate(obj); }
            catch { /* não abortar o reload nem os demais pares */ }
        }
#endif

        /// <summary>
        /// Base: disco cinza-escuro translúcido PREENCHIDO + contorno fino —
        /// o mesmo material dos botões de ação (Frente 7), como na referência.
        ///
        /// Calibração (ciclo de polimento 2, pixels medidos):
        /// - Referência: o disco dos 4 botões sobre o céu (~123,176,223) mede
        ///   ~(80,106,133) nos quatro; o disco do joystick (centro ~182,755)
        ///   sobre o piso escuro (~50,59,78) mede ~(44,50,63), com as linhas
        ///   do piso bem atenuadas dentro do disco — ou seja, base preenchida,
        ///   não só o anel.
        /// - Captura 2 (antes): preenchimento (0,05;0,07;0,10; α0,38) com o
        ///   tint idle de 0,92 do VirtualJoystick = α efetivo 0,35. Sobre o
        ///   piso da captura (fora do disco ~88,110,138) o interior media
        ///   ~(72,90,114): alfa efetivo em sRGB de só ~0,21, porque o projeto
        ///   é Linear (m_ActiveColorSpace: 1) e o blending em Linear rende
        ///   bem menos que o alfa nominal — o cenário atravessava a base.
        ///   (A simulação do blending em Linear reproduz a captura ao pixel:
        ///   previsto (72,91,114) × medido (72,90,114).)
        /// - Correção: mesmo preenchimento calibrado dos botões
        ///   (0,11;0,14;0,18), com α assado de 0,70 para compensar o tint
        ///   idle de 0,92 → α efetivo idle 0,644 ≈ os 0,64 da Frente 7;
        ///   pressionado (tint branco) α 0,70, disco um pouco mais firme.
        ///   Previsto em Linear: sobre o piso da captura 2 ~(58,73,92)
        ///   (disco escuro definido, cenário ainda visível através dele);
        ///   sobre céu como o da referência ~(79,113,144), igual ao disco
        ///   dos botões na mesma tela.
        /// </summary>
        public static Sprite Base => Ensure(ref s_Base, ref s_BaseTex,
            ref s_BasePendingSprite, ref s_BasePendingTex, Kind.Base);

        /// <summary>Controle interno: cinza claro (como na referência), contorno
        /// branco fino e sombreamento radial bem discreto (sem brilho).</summary>
        public static Sprite Knob => Ensure(ref s_Knob, ref s_KnobTex,
            ref s_KnobPendingSprite, ref s_KnobPendingTex, Kind.Knob);

        /// <summary>Setinha de direção (chevron apontando para cima; girar o
        /// RectTransform para as outras direções). Branca — tingir via Image.</summary>
        public static Sprite Chevron => Ensure(ref s_Chevron, ref s_ChevronTex,
            ref s_ChevronPendingSprite, ref s_ChevronPendingTex, Kind.Chevron);

        /// <summary>
        /// Cache hit (par sprite+textura vivo, sem pendente): devolve o
        /// sprite sem alocar nem rasterizar — é o caminho de todo rebuild
        /// do HUD (o Kind evita delegate/lambda por acesso; os dois testes
        /// do pendente são só "== null"). Miss (primeira vez, um dos dois
        /// destruído à força, ou pendente registrado): destrói pendente e
        /// sobrevivente do par — sem vazar textura órfã nem devolver
        /// sprite sem textura — e gera o par novo. Só main thread, como
        /// todo Texture2D/Sprite.
        /// </summary>
        private static Sprite Ensure(ref Sprite sprite, ref Texture2D texture,
            ref Sprite pendingSprite, ref Texture2D pendingTexture, Kind kind)
        {
            if (sprite != null && texture != null
                && pendingSprite == null && pendingTexture == null)
                return sprite;
            if (pendingSprite != null || pendingTexture != null)
            {
                // Pendente de falha anterior: destrói antes de qualquer
                // hit/geração, senão o sobrevivente HideAndDontSave fica
                // registrado p/ sempre sem ninguém tentar de novo.
                // Captura e zera antes (mesma regra do par abaixo): se o
                // Destroy lançar de novo, o sobrevivente volta p/ o slot
                // de pendente e a falha propaga p/ retry no próximo acesso.
                Sprite oldPendingSprite = pendingSprite;
                Texture2D oldPendingTexture = pendingTexture;
                pendingSprite = null;
                pendingTexture = null;
                System.Exception pendingFailure = DestroySurvivors(
                    oldPendingSprite, oldPendingTexture,
                    out Sprite failedPendingSprite, out Texture2D failedPendingTexture);
                if (pendingFailure != null)
                {
                    RegisterPending(ref pendingSprite, ref pendingTexture,
                        failedPendingSprite, failedPendingTexture);
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo
                        .Capture(pendingFailure).Throw();
                }
                // Par já estava completo (só o pendente bloqueava o hit)
                // ou reentrância durante o Destroy o completou/registrou
                // pendente novo: revalida do topo em vez de cair no miss
                // e destruir o par vivo.
                if (sprite != null && texture != null)
                    return Ensure(ref sprite, ref texture,
                        ref pendingSprite, ref pendingTexture, kind);
                // Par incompleto: segue p/ o miss. Pendente que a
                // reentrância tiver registrado fica p/ o próximo acesso
                // destruir (o hit o bloqueia até lá) — registrado, não
                // órfão.
            }
            // Captura e zera ANTES de destruir: Destroy em jogo é diferido,
            // então destruir com os campos ainda apontando p/ o par deixaria
            // um sprite pendente de destruição "vivo" (== null falso) no
            // cache — e, se a destruição da textura lançasse, o próximo
            // acesso no mesmo frame devolveria esse sprite condenado. Com
            // os campos zerados, falha ao destruir/gerar deixa miss p/ o
            // retry — registrando antes qualquer sobrevivente ainda vivo
            // no pendente, p/ a referência não morrer com o frame.
            Sprite oldSprite = sprite;
            Texture2D oldTexture = texture;
            sprite = null;
            texture = null;
            System.Exception destroyFailure = DestroySurvivors(oldSprite, oldTexture,
                out Sprite failedSprite, out Texture2D failedTexture);
            if (destroyFailure != null)
            {
                // Destroy lançou: o sobrevivente pode seguir vivo e, com os
                // campos zerados, a última referência morreria com este
                // frame — órfão HideAndDontSave vitalício e par duplicado
                // no retry. Registra no pendente (não nos campos do par:
                // reentrância durante o Destroy pode ter cacheado par
                // novo, e sobrescrevê-lo vazaria o novo) p/ o próximo
                // acesso tentar destruir de novo antes de hit/geração.
                RegisterPending(ref pendingSprite, ref pendingTexture,
                    failedSprite, failedTexture);
                System.Runtime.ExceptionServices.ExceptionDispatchInfo
                    .Capture(destroyFailure).Throw();
            }
            // Reentrância (callback durante o DestroyImmediate em edit
            // mode) pode ter cacheado um par novo: revalida em vez de
            // sobrescrever os campos e vazar esse par HideAndDontSave.
            if (sprite != null || texture != null)
                return Ensure(ref sprite, ref texture,
                    ref pendingSprite, ref pendingTexture, kind);
            // Gera em locais e só cacheia o par completo e validado: gravar
            // direto nos campos (out texture) exporia par pela metade e
            // cachearia um Build que devolvesse sprite/textura null ou
            // fake-null, vazando o sobrevivente a cada retry.
            Texture2D builtTexture = null;
            Sprite built;
            try
            {
                built = Build(kind, out builtTexture);
            }
            catch
            {
                // Build falhou: Make* expôs a textura no out antes de
                // lançar e já tentou destruí-la. Se ela segue viva (o
                // Destroy da limpeza também falhou), registra no pendente
                // p/ o retry destruir — dropar a referência aqui vazaria
                // órfã HideAndDontSave, inclusive se reentrância durante a
                // limpeza cacheou par novo (o pendente não o sobrescreve).
                // O sprite da falha não precisa de slot: ou foi destruído,
                // ou ainda não tinha HideAndDontSave (hideFlags é o último
                // setter em FinishCachedSprite) e o UnloadUnusedAssets o
                // reclama.
                RegisterPending(ref pendingSprite, ref pendingTexture,
                    null, builtTexture);
                throw;
            }
            if (sprite != null || texture != null)
            {
                // Reentrância durante o build cacheou outro par: o nosso
                // virou redundante — destrói e devolve o cacheado. Se a
                // destruição do redundante falhar, registra no pendente
                // em vez de dropar o sobrevivente HideAndDontSave.
                DestroyOrRegisterPending(built,
                    ref pendingSprite, ref pendingTexture);
                DestroyOrRegisterPending(builtTexture,
                    ref pendingSprite, ref pendingTexture);
                return Ensure(ref sprite, ref texture,
                    ref pendingSprite, ref pendingTexture, kind);
            }
            if (built == null || builtTexture == null)
            {
                // Limpeza do par incompleto falhando, o sobrevivente vai
                // p/ o pendente (mesma regra dos caminhos acima) — sem
                // depender de os campos do par estarem vazios, pois
                // callback do Destroy pode ter registrado par novo.
                DestroyOrRegisterPending(built,
                    ref pendingSprite, ref pendingTexture);
                DestroyOrRegisterPending(builtTexture,
                    ref pendingSprite, ref pendingTexture);
                throw new System.InvalidOperationException(
                    "Build devolveu par sprite/textura incompleto para " + kind);
            }
            texture = builtTexture;
            sprite = built;
            return built;
        }

        /// <summary>
        /// Registra sobrevivente cuja destruição falhou no slot de
        /// pendente, por objeto: slot ocupado (fake-null conta como
        /// livre) ou objeto já destruído não registra. Slot ocupado só
        /// acontece com pendente anterior ainda não drenado + nova falha
        /// na mesma janela — aí o novo sobrevivente fica sem slot,
        /// resíduo aceito (exige duas falhas de Destroy sem um acesso
        /// bem-sucedido entre elas).
        /// </summary>
        private static void RegisterPending(ref Sprite pendingSprite,
            ref Texture2D pendingTexture, Sprite failedSprite, Texture2D failedTexture)
        {
            if (failedSprite != null && pendingSprite == null)
                pendingSprite = failedSprite;
            if (failedTexture != null && pendingTexture == null)
                pendingTexture = failedTexture;
        }

        /// <summary>
        /// Destrói objeto redundante/incompleto; se o Destroy lançar e o
        /// objeto seguir vivo, registra no pendente p/ o próximo acesso
        /// tentar de novo em vez de dropar a última referência. Não
        /// lança: quem chama já está devolvendo o par cacheado ou
        /// propagando a falha do Build.
        /// </summary>
        private static void DestroyOrRegisterPending(Sprite obj,
            ref Sprite pendingSprite, ref Texture2D pendingTexture)
        {
            if (obj == null)
                return;
            try { DestroyCached(obj); }
            catch { RegisterPending(ref pendingSprite, ref pendingTexture, obj, null); }
        }

        private static void DestroyOrRegisterPending(Texture2D obj,
            ref Sprite pendingSprite, ref Texture2D pendingTexture)
        {
            if (obj == null)
                return;
            try { DestroyCached(obj); }
            catch { RegisterPending(ref pendingSprite, ref pendingTexture, null, obj); }
        }

        /// <summary>
        /// Destrói os dois sobreviventes do par antigo, tentando o segundo
        /// mesmo se o primeiro lançar (senão a textura HideAndDontSave
        /// vazaria órfã). Não lança: devolve a primeira falha e, nos out,
        /// quem cuja destruição falhou, p/ o Ensure registrar o
        /// sobrevivente p/ retry antes de relançar — lançar daqui
        /// droparia a última referência de um objeto ainda vivo.
        /// </summary>
        private static System.Exception DestroySurvivors(Sprite oldSprite, Texture2D oldTexture,
            out Sprite failedSprite, out Texture2D failedTexture)
        {
            failedSprite = null;
            failedTexture = null;
            System.Exception failure = null;
            if (oldSprite != null)
            {
                try { DestroyCached(oldSprite); }
                catch (System.Exception e) { failure = e; failedSprite = oldSprite; }
            }
            if (oldTexture != null)
            {
                try { DestroyCached(oldTexture); }
                catch (System.Exception e)
                {
                    if (failure == null) failure = e;
                    failedTexture = oldTexture;
                }
            }
            return failure;
        }

        /// <summary>
        /// Limpeza best-effort nos caminhos de falha: ignora fake-null (sem
        /// Destroy(null) ruidoso) e engole falha do próprio Destroy p/ não
        /// mascarar a exceção original que está sendo propagada — se o
        /// Destroy falhar, não há outro meio de reclamar o objeto.
        /// </summary>
        private static void DestroyQuietly(Object obj)
        {
            if (obj == null)
                return;
            try { DestroyCached(obj); }
            catch { /* preservar a exceção original / o par já cacheado */ }
        }

        private static Sprite Build(Kind kind, out Texture2D texture)
        {
            switch (kind)
            {
                case Kind.Base:
                    return MakeCircleSprite("JoystickBase", 256,
                        fillCenter: new Color(0.11f, 0.14f, 0.18f, 0.70f),
                        fillEdge: new Color(0.11f, 0.14f, 0.18f, 0.70f),
                        ringColor: new Color(1f, 1f, 1f, 0.50f),
                        ringWidth: 3f, out texture);
                case Kind.Knob:
                    return MakeCircleSprite("JoystickKnob", 160,
                        fillCenter: new Color(0.82f, 0.83f, 0.85f, 0.96f),
                        fillEdge: new Color(0.70f, 0.72f, 0.74f, 0.96f),
                        ringColor: new Color(1f, 1f, 1f, 0.90f),
                        ringWidth: 4f, out texture);
                case Kind.Chevron:
                    return MakeChevronSprite("JoystickChevron", 72, out texture);
                default:
                    // Kind inválido é bug do chamador: não mascarar gerando
                    // um chevron. Os campos já estão zerados no Ensure, o
                    // throw não vaza nada nem cacheia par errado.
                    throw new System.ArgumentOutOfRangeException(
                        "kind", kind, "Kind de sprite desconhecido");
            }
        }

        /// <summary>Destroy diferido em jogo; imediato em edit mode, onde Destroy é erro.</summary>
        private static void DestroyCached(Object obj)
        {
            if (Application.isPlaying)
                Object.Destroy(obj);
            else
                Object.DestroyImmediate(obj);
        }

        /// <summary>Círculo com preenchimento (gradiente radial centro→borda),
        /// contorno fino e antialiasing de ~1 px nas transições.</summary>
        private static Sprite MakeCircleSprite(string name, int size,
            Color fillCenter, Color fillEdge, Color ringColor, float ringWidth,
            out Texture2D texture)
        {
            // Expõe a textura no out já na criação (não só no sucesso):
            // se rasterizar/criar falhar e o Destroy da limpeza também
            // falhar, o Ensure registra a textura ainda viva como
            // sobrevivente p/ retry em vez de vazar órfã (ver Ensure).
            // Quem cacheia o par continua sendo só o Ensure, no sucesso.
            texture = null;
            Texture2D tex = NewTexture(name, size);
            texture = tex;
            try
            {
                // Linha a linha com buffer reutilizado: gerar não aloca o
                // Color[size*size] inteiro (1 MB só na base).
                var row = new Color[size];
                float c = size / 2f;
                float r = size / 2f - 1.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = x + 0.5f - c;
                        float dy = y + 0.5f - c;
                        float dist = Mathf.Sqrt(dx * dx + dy * dy);
                        float d = dist - r; // < 0 dentro do círculo

                        Color fill = Color.Lerp(fillCenter, fillEdge, Mathf.Clamp01(dist / r));
                        // Transição suave preenchimento → contorno.
                        float ringT = Mathf.Clamp01(d + ringWidth + 0.5f);
                        Color col = Color.Lerp(fill, ringColor, ringT);
                        col.a *= Mathf.Clamp01(0.5f - d); // suaviza a borda externa
                        row[x] = col;
                    }
                    tex.SetPixels(0, y, size, 1, row);
                }
                return FinishCachedSprite(name, tex, size);
            }
            catch
            {
                // Sem textura órfã HideAndDontSave se rasterizar/criar
                // falhar — e sem mascarar a falha se o Destroy falhar
                // (aí o out acima deixa o Ensure registrar o sobrevivente).
                DestroyQuietly(tex);
                throw;
            }
        }

        /// <summary>Chevron "^" desenhado como distância a dois segmentos de
        /// reta, com pontas arredondadas e antialiasing.</summary>
        private static Sprite MakeChevronSprite(string name, int size,
            out Texture2D texture)
        {
            // Idem MakeCircleSprite: out exposto já na criação p/ o
            // Ensure registrar sobrevivente se a limpeza falhar.
            texture = null;
            Texture2D tex = NewTexture(name, size);
            texture = tex;
            try
            {
                // Coordenadas de textura: y para cima. Vértice no topo.
                var apex = new Vector2(size * 0.50f, size * 0.72f);
                var left = new Vector2(size * 0.20f, size * 0.32f);
                var right = new Vector2(size * 0.80f, size * 0.32f);
                const float halfThickness = 4.5f;

                var row = new Color[size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        var p = new Vector2(x + 0.5f, y + 0.5f);
                        float d = Mathf.Min(
                            DistancePointSegment(p, left, apex),
                            DistancePointSegment(p, apex, right));
                        float a = Mathf.Clamp01(halfThickness + 0.5f - d);
                        row[x] = new Color(1f, 1f, 1f, a);
                    }
                    tex.SetPixels(0, y, size, 1, row);
                }
                return FinishCachedSprite(name, tex, size);
            }
            catch
            {
                DestroyQuietly(tex);
                throw;
            }
        }

        // Sem object initializer: um setter que lançasse depois do
        // hideFlags vazaria textura HideAndDontSave órfã, sem referência
        // p/ destruir. Aqui o catch destrói explicitamente, e o hideFlags
        // vai por último — a construção é síncrona na main thread, nenhum
        // UnloadUnusedAssets roda no meio; se um setter anterior falhar e
        // até o Destroy falhar, a textura ainda não é HideAndDontSave e o
        // UnloadUnusedAssets a reclama.
        private static Texture2D NewTexture(string name, int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            try
            {
                tex.name = name;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                tex.hideFlags = HideFlags.HideAndDontSave;
                return tex;
            }
            catch
            {
                DestroyQuietly(tex);
                throw;
            }
        }

        // HideAndDontSave inclui DontUnloadUnusedAsset: rebuild (Images
        // destruídas, sprite sem referência) + UnloadUnusedAssets não
        // destrói o cache nem força regeneração. Custo fixo intencional:
        // ~0,5 MB de textura com mipmaps, uma vez. makeNoLongerReadable
        // libera a cópia de CPU após o upload (ninguém relê os pixels).
        private static Sprite FinishCachedSprite(string name, Texture2D tex, int size)
        {
            tex.Apply(true, true);
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            // Create pode devolver null: sem o teste, o cache guardaria
            // null e cada retry vazaria mais uma textura HideAndDontSave.
            // Lançar faz o catch do chamador destruir a textura.
            if (sprite == null)
                throw new System.InvalidOperationException(
                    "Sprite.Create devolveu null para " + name);
            try
            {
                sprite.name = name;
                sprite.hideFlags = HideFlags.HideAndDontSave;
                return sprite;
            }
            catch
            {
                // Não depender do UnloadUnusedAssets: destrói o sprite já,
                // senão ele sobrevive apontando p/ a textura que o catch
                // do chamador destrói — e, se o hideFlags tiver pegado
                // antes da falha, vaza órfão vitalício.
                DestroyQuietly(sprite);
                throw;
            }
        }

        private static float DistancePointSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            float t = lenSq > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
