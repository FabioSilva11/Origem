using Origem.HudMobile.HealthInventory;
using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.WeaponHud
{
    /// <summary>
    /// Frente 1 da fase 4 — CARD DE ARMAS no formato da referência
    /// (ref-card-armas.jpg; Fabio não gostou do card da fase 3), com o
    /// NOSSO visual: fundo escuro semitransparente calibrado, branco,
    /// bordas finas, sem amarelo Free Fire e sem neon. A lógica
    /// (troca principal↔secundária, desarmar pelo punho, munição real)
    /// é da Frente 2 via WeaponCardState/WeaponHudUpdater; aqui só a
    /// construção visual e as referências que o updater consome.
    ///
    /// FORMATO (organização do exemplo, px da referência 1672×941,
    /// área segura; medição da Frente 6 sobre a referência):
    /// - "MedidorMunicao" (card grande): canto SUPERIOR DIREITO,
    ///   360×113, margem direita 24, margem superior 20 (a margem de
    ///   88 da fase 3 era p/ uma engrenagem no canto que acabou
    ///   ficando à esquerda, junto ao painel do jogador — o topo
    ///   direito está livre). Dentro: munição grande à esquerda
    ///   ("atual / pente", fonte ~40), "Recarregar" embaixo dela
    ///   (fonte 21), silhueta/ícone REAL da arma principal ocupando
    ///   o card até perto da borda direita, como na referência
    ///   (polimento: antes terminava a 68px da borda, com espaço
    ///   morto onde a referência tem a faixa amarela; agora o
    ///   retângulo do ícone é 236×86 encostado à direita e a
    ///   silhueta do rifle 256×100, preserveAspect sem deformar,
    ///   exibe ~220×86 em x 132–352 do card — só ~8px de respiro à
    ///   direita e começo logo após a munição; ícones mais altos
    ///   que largos, ex. pistola 128×100 ou o punho desarmado,
    ///   exibem 86 de altura centrados no mesmo retângulo), barra fina do
    ///   pente na base com inset 10. SEM nome da arma (como na
    ///   referência). Borda com destaque/acento branco (mais grossa e
    ///   clara que a dos slots, sem amarelo). Tocar no card recarrega
    ///   (updater.RequestReload; desarmado, a Frente 2 decide se o
    ///   toque rearma a principal — SelectPrincipal do contrato).
    ///   Em 16:9 ocupa x 1288–1648, y(de cima) 20–133; centro (1468, 76,5).
    /// - "FileiraArmas": logo ABAIXO, vão de 10, mesma largura e
    ///   bordas alinhadas com o card (360×115) — 3 slots quadrados
    ///   de ~114,7×115 com vãos de 8: "SlotSecundaria0",
    ///   "SlotSecundaria1" e "SlotPunho" (nomes estáveis da fase 4;
    ///   os SlotArma0..3 da fase 3 saíram). Cada slot: ícone grande
    ///   centrado na parte alta (arma real da secundária; punho no
    ///   terceiro) e munição real pequena no canto inferior esquerdo
    ///   (fonte 16, "atual/pente"; no punho, nada — sem "∞"
    ///   inventado, o template não tem munição reserva). Polimento
    ///   dos ícones: secundárias em retângulo 104×72 (quase a
    ///   largura toda do slot de ~114,7; rifle 256×100 exibe
    ///   ~104×41 em vez dos ~88×34 de antes, pistola 128×100 exibe
    ///   ~92×72) e punho em 68×68 — o punho é quadrado, então um
    ///   retângulo menor que o das armas equilibra a área visual
    ///   entre os três slots em vez de o punho dominar a fileira.
    ///   Sem nome
    ///   nos slots, bordas neutras finas. Tocar numa secundária troca
    ///   com a principal (updater.SelectSecondary(slot)); tocar no
    ///   punho desarma (updater.SelectFist()).
    ///   Em 16:9 ocupa x 1288–1648, y(de cima) 143–258; centros dos
    ///   slots em x 1345,3/1468/1590,7, y 200,5.
    /// - Bloco total: termina a 258px do topo — dentro do teto de
    ///   260px combinado com os botões de ação (vão ≥215,9px até o
    ///   toque do botão de correr no pior caso, 20:9). Não crescer
    ///   além disso.
    ///
    /// ÂNCORAS: canto superior direito (1,1) com tamanho fixo em px de
    /// referência, como os botões de ação — o conjunto fica colado no
    /// canto em qualquer proporção (em 4:3, canvas ~1448px, ocupa
    /// x 1064–1424, longe do minimapa superior esquerdo; em 20:9 idem
    /// à direita). Pivô (1,1) nos dois elementos: redimensionar na
    /// personalização cresce para a esquerda/baixo, mantendo o canto
    /// ancorado.
    ///
    /// CONTRATO COM A FRENTE 2 (updater/WeaponCardState):
    /// - Init recebe as mesmas referências de antes, com os arrays de
    ///   slots agora de tamanho SlotCount=3 na ordem
    ///   [secundária 0, secundária 1, punho].
    /// - nameText vai NULL (card sem nome da arma, como a referência)
    ///   e slotNames vai com os 3 itens NULL (slots sem nome) — o
    ///   updater NÃO deve escrever neles; estado "desarmado" se
    ///   comunica pelo StatusMunicao/ícone/munição do card.
    /// - Cliques chamam updater.RequestReload() (card),
    ///   updater.SelectSecondary(0|1) e updater.SelectFist() — a
    ///   Frente 2 expõe esses métodos delegando ao WeaponCardState
    ///   (SelectSecondary/SelectFist/SelectPrincipal do
    ///   COORDENACAO4.md). Enquanto a Frente 2 não pousa, este
    ///   arquivo não compila sozinho (métodos ainda inexistentes no
    ///   updater da fase 3) — esperado e reportado.
    /// - Destaque de seleção sem amarelo: slot ativo (secundária
    ///   equipada ou punho desarmado) com BorderSelected tingido de
    ///   branco forte (α~0,9), NÃO HudTheme.SelectedBorder (amarelo).
    /// - Ícone do punho: FistIcon.cs (Frente 5) ainda não existia
    ///   quando esta frente pousou — o SlotPunho nasce com um
    ///   placeholder simples desenhado por código (silhueta branca
    ///   de punho, ver FistPlaceholderSprite). Quando a Frente 5
    ///   pousar, o updater atribui o sprite dela em slotIcons[2]
    ///   (ou esta frente passa a referenciá-lo aqui).
    ///
    /// PERSONALIZAÇÃO (ids estáveis p/ a Frente 4 catalogar):
    /// "WeaponHud/MedidorMunicao" e "WeaponHud/FileiraArmas" (grupo),
    /// com slots "WeaponHud/FileiraArmas/SlotSecundaria0",
    /// ".../SlotSecundaria1" e ".../SlotPunho". Filhos do card:
    /// IconeArma, Municao, StatusMunicao,
    /// MunicaoTrilha/MunicaoPreenchimento, Borda. Filhos de cada
    /// slot: Icone, Municao, Borda. A mira central continua fora da
    /// personalização, fixa no centro (nada aqui mexe nela).
    /// </summary>
    [HudModule(65)]
    public sealed class WeaponHudModule : IHudModule
    {
        /// <summary>Slots da fileira: secundária 0, secundária 1 e punho.</summary>
        public const int SlotCount = 3;

        /// <summary>Índice do slot do punho nos arrays passados ao updater.</summary>
        public const int FistSlotIndex = 2;

        /// <summary>
        /// Alias do nome da fase 3 (o updater antigo dimensiona os
        /// arrays por ele); na fase 4 vale SlotCount. A Frente 2 pode
        /// migrar p/ SlotCount e este alias sai depois.
        /// </summary>
        public const int MaxOptions = SlotCount;

        // Conjunto card+fileira (px da referência): canto superior direito.
        private const float ClusterWidth = 360f;
        private const float RightMargin = 24f;
        private const float MeterTopMargin = 20f; // topo livre (engrenagem ficou à esquerda)
        private const float MeterHeight = 113f;
        private const float RowGap = 10f;
        private const float RowHeight = 115f; // slot ~114,7 de largura ⇒ quadrado
        private const float SlotGap = 8f;

        // Destaque do card grande: branco mais presente que o dos slots
        // (acento da referência sem o amarelo).
        private static readonly Color MeterBorderColor = new Color(1f, 1f, 1f, 0.40f);

        private static readonly string[] SlotNames =
            { "SlotSecundaria0", "SlotSecundaria1", "SlotPunho" };

        public void Build(RectTransform root)
        {
            var moduleRoot = HudTheme.Rect(root, "WeaponHud",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var updater = moduleRoot.gameObject.AddComponent<WeaponHudUpdater>();

            BuildMeter(moduleRoot, updater,
                out Image meterIcon, out Text ammoText,
                out Text statusText, out Image barFill, out RectTransform meter);
            BuildWeaponRow(moduleRoot, updater,
                out RectTransform row,
                out GameObject[] slotRoots, out Image[] slotIcons,
                out Text[] slotAmmos, out Image[] slotBorders);

            // Sem nome da arma no card e sem nome nos slots (referência):
            // nameText e slotNames vão null — ver contrato no doc da classe.
            updater.Init(meter.gameObject, meterIcon, ammoText, null,
                statusText, barFill, row.gameObject,
                slotRoots, slotIcons, new Text[SlotCount], slotAmmos, slotBorders);
        }

        // ------------------------------------------------------------------ card grande (principal, topo direito)

        private static void BuildMeter(RectTransform parent, WeaponHudUpdater updater,
            out Image meterIcon, out Text ammoText,
            out Text statusText, out Image barFill, out RectTransform meter)
        {
            // Ancorado no canto superior direito, tamanho fixo em px de
            // referência (ver doc da classe). Pivô (1,1) estável.
            meter = HudTheme.Rect(parent, "MedidorMunicao",
                Vector2.one, Vector2.one,
                new Vector2(-(RightMargin + ClusterWidth), -(MeterTopMargin + MeterHeight)),
                new Vector2(-RightMargin, -MeterTopMargin));
            meter.pivot = Vector2.one;
            meter.offsetMin = new Vector2(-(RightMargin + ClusterWidth),
                -(MeterTopMargin + MeterHeight));
            meter.offsetMax = new Vector2(-RightMargin, -MeterTopMargin);

            // Fundo calibrado; é a área de toque (recarregar).
            var background = AddSlicedImage(meter, HealthInventoryIcons.Panel,
                HealthInventoryModule.PanelBackground, raycast: true);
            var button = meter.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None; // sem brilho ao tocar
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.targetGraphic = background;
            button.onClick.AddListener(updater.RequestReload);

            // Munição grande à esquerda: atual em destaque + "/ pente"
            // menor (rich text montado pelo updater, fonte ~40/20). Sem
            // reserva: o template não tem munição reserva.
            var ammoRect = HudTheme.Rect(meter, "Municao",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(14f, -62f), new Vector2(140f, -10f));
            ammoText = HudTheme.AddText(ammoRect, "--", 40,
                TextAnchor.MiddleLeft, HudTheme.TextWhite, FontStyle.Bold);

            // Silhueta/ícone REAL da arma principal (WeaponData.weaponIcon,
            // trocado pelo updater), ocupando o card até perto da borda
            // direita como na referência, sem rotação e sem deformar
            // (preserveAspect). Polimento: o retângulo antigo (180×70,
            // x 112–292) deixava 68px mortos à direita, onde a
            // referência tem a faixa amarela (que não copiamos). Agora
            // são 236×86 encostados à direita (x 124–360, topo 8–94):
            // o rifle 256×100 exibe ~220×86 centrado (x ~132–352, só
            // ~8px de respiro à direita, começo logo após a munição e
            // o "Recarregar", sem cobri-los); pistola/punho, mais
            // altos, exibem 86 de altura centrados no mesmo espaço.
            // A base (94) fica acima da barra do pente (topo 101).
            var iconRect = HudTheme.Rect(meter, "IconeArma",
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-236f, -94f), new Vector2(0f, -8f));
            meterIcon = AddPlainImage(iconRect, HealthInventoryIcons.Rifle, Color.white);
            meterIcon.preserveAspect = true;

            // "Recarregar" embaixo da munição, sempre visível como na
            // referência (o updater troca p/ "Recarregando…" durante a
            // recarga e clareia o texto quando falta munição no pente).
            var statusRect = HudTheme.Rect(meter, "StatusMunicao",
                Vector2.zero, Vector2.zero,
                new Vector2(14f, 18f), new Vector2(174f, 46f));
            statusText = HudTheme.AddText(statusRect, "Recarregar", 21,
                TextAnchor.MiddleLeft, HudTheme.TextDim, FontStyle.Normal);

            // Barra fina do pente na base, inset 10 (fração atual/máximo;
            // sobe durante a recarga).
            var track = HudTheme.Rect(meter, "MunicaoTrilha",
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(10f, 7f), new Vector2(-10f, 12f));
            AddPlainImage(track, HealthInventoryIcons.BarRoundedRect,
                new Color(0f, 0f, 0f, 0.40f));
            var fillRect = HudTheme.Rect(track, "MunicaoPreenchimento",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            barFill = AddPlainImage(fillRect, HealthInventoryIcons.BarRoundedRect,
                HudTheme.TextWhite);
            barFill.type = Image.Type.Filled;
            barFill.fillMethod = Image.FillMethod.Horizontal;
            barFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            barFill.fillAmount = 1f;

            // Borda de destaque do card (acento branco, mais grossa/clara
            // que a neutra dos slots; sem amarelo).
            var border = HudTheme.Rect(meter, "Borda",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            AddSlicedImage(border, HealthInventoryIcons.BorderSelected,
                MeterBorderColor, raycast: false);
        }

        // ------------------------------------------------------------------ fileira de slots (abaixo do card)

        private static void BuildWeaponRow(RectTransform parent, WeaponHudUpdater updater,
            out RectTransform row,
            out GameObject[] slotRoots, out Image[] slotIcons,
            out Text[] slotAmmos, out Image[] slotBorders)
        {
            float rowTop = MeterTopMargin + MeterHeight + RowGap; // 143 na referência
            row = HudTheme.Rect(parent, "FileiraArmas",
                Vector2.one, Vector2.one,
                new Vector2(-(RightMargin + ClusterWidth), -(rowTop + RowHeight)),
                new Vector2(-RightMargin, -rowTop));
            row.pivot = Vector2.one;
            row.offsetMin = new Vector2(-(RightMargin + ClusterWidth), -(rowTop + RowHeight));
            row.offsetMax = new Vector2(-RightMargin, -rowTop);

            slotRoots = new GameObject[SlotCount];
            slotIcons = new Image[SlotCount];
            slotAmmos = new Text[SlotCount];
            slotBorders = new Image[SlotCount];

            float slotWidth = (ClusterWidth - (SlotCount - 1) * SlotGap) / SlotCount; // ~114,7
            for (int i = 0; i < SlotCount; i++)
            {
                float x = i * (slotWidth + SlotGap);
                var slot = HudTheme.Rect(row, SlotNames[i],
                    new Vector2(x / ClusterWidth, 0f),
                    new Vector2((x + slotWidth) / ClusterWidth, 1f),
                    Vector2.zero, Vector2.zero);
                slot.pivot = new Vector2(0.5f, 0.5f);
                slot.offsetMin = Vector2.zero;
                slot.offsetMax = Vector2.zero;
                slotRoots[i] = slot.gameObject;

                var background = AddSlicedImage(slot, HealthInventoryIcons.Panel,
                    HealthInventoryModule.PanelBackground, raycast: true);
                var button = slot.gameObject.AddComponent<Button>();
                button.transition = Selectable.Transition.None; // sem brilho ao tocar
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                button.targetGraphic = background;
                if (i == FistSlotIndex)
                {
                    // Punho: desarma (só mãos) — lógica da Frente 2.
                    button.onClick.AddListener(updater.SelectFist);
                }
                else
                {
                    // Secundária: troca de lugar com a principal — Frente 2.
                    int captured = i;
                    button.onClick.AddListener(() => updater.SelectSecondary(captured));
                }

                // Ícone grande centrado na parte alta do slot: arma real da
                // secundária (WeaponData.weaponIcon, via updater) ou o
                // punho (placeholder até a Frente 5 pousar o FistIcon).
                // Polimento: o retângulo único antigo (88×64) deixava o
                // rifle 256×100 exibindo só ~88×34 — pequeno e achatado
                // no slot de ~114,7×115 — enquanto o punho quadrado
                // exibia 64×64 e dominava a fileira. Agora as
                // secundárias usam 104×72 (quase a largura toda do
                // slot: rifle ~104×41, pistola 128×100 ~92×72) e o
                // punho 68×68, equilibrando a área visual dos três.
                // Base do ícone (82 do topo nas secundárias, 80 no
                // punho) fica acima da munição do canto inferior.
                bool isFist = i == FistSlotIndex;
                var iconRect = HudTheme.Rect(slot, "Icone",
                    new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    isFist ? new Vector2(-34f, -80f) : new Vector2(-52f, -82f),
                    isFist ? new Vector2(34f, -12f) : new Vector2(52f, -10f));
                slotIcons[i] = AddPlainImage(iconRect,
                    i == FistSlotIndex ? FistPlaceholderSprite : HealthInventoryIcons.Rifle,
                    Color.white);
                slotIcons[i].preserveAspect = true;

                // Munição real pequena no canto inferior esquerdo (onde a
                // referência põe o "∞" — aqui número real ou nada: no
                // punho nasce vazia e o updater mantém vazia).
                var ammoRect = HudTheme.Rect(slot, "Municao",
                    new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(10f, 9f), new Vector2(80f, 31f));
                slotAmmos[i] = HudTheme.AddText(ammoRect,
                    i == FistSlotIndex ? string.Empty : "--/--", 16,
                    TextAnchor.MiddleLeft, HudTheme.TextDim, FontStyle.Normal);

                // Borda fina neutra; o destaque branco do slot ativo é do
                // updater (ver contrato no doc da classe, sem amarelo).
                var borderRect = HudTheme.Rect(slot, "Borda",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                slotBorders[i] = AddSlicedImage(borderRect,
                    HealthInventoryIcons.BorderThin,
                    HealthInventoryModule.BorderColor, raycast: false);
            }
        }

        // ------------------------------------------------------------------ placeholder do punho (Frente 5)

        private static Sprite s_FistPlaceholder;

        /// <summary>
        /// PLACEHOLDER simples do ícone do punho enquanto o FistIcon.cs
        /// (Frente 5) não pousa: silhueta branca de punho fechado
        /// desenhada por código (palma arredondada + dedos + polegar),
        /// no mesmo espírito dos ícones reais das armas. Trocar pelo
        /// sprite da Frente 5 quando existir (updater atribui em
        /// slotIcons[FistSlotIndex] ou esta frente referencia aqui).
        /// </summary>
        private static Sprite FistPlaceholderSprite =>
            s_FistPlaceholder ??= BuildFistPlaceholder();

        private static Sprite BuildFistPlaceholder()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Coordenadas normalizadas 0..1, y p/ cima.
                float u = (x + 0.5f) / size;
                float v = (y + 0.5f) / size;
                float d = FistSdf(u, v);
                float a = Mathf.Clamp01(0.5f - d * size); // suavização ~1px
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>SDF aproximada de um punho fechado (negativo = dentro).</summary>
        private static float FistSdf(float u, float v)
        {
            // Palma: retângulo arredondado centrado, levemente à esquerda.
            float d = RoundedBoxSdf(u, v, 0.47f, 0.38f, 0.30f, 0.27f, 0.15f);
            // Quatro dedos dobrados no topo (círculos lado a lado).
            for (int i = 0; i < 4; i++)
            {
                float cx = 0.255f + i * 0.145f;
                float cy = 0.75f - Mathf.Abs(i - 1.5f) * 0.025f;
                d = Mathf.Min(d, CircleSdf(u, v, cx, cy, 0.082f));
            }
            // Polegar cruzado na frente, à direita.
            d = Mathf.Min(d, RoundedBoxSdf(u, v, 0.73f, 0.46f, 0.12f, 0.19f, 0.10f));
            // Pulso embaixo.
            d = Mathf.Min(d, RoundedBoxSdf(u, v, 0.45f, 0.12f, 0.19f, 0.11f, 0.05f));
            // Vãos entre os dedos e vinco sob eles (recortes na silhueta,
            // senão vira um bloco único).
            for (int i = 0; i < 3; i++)
            {
                float cx = 0.255f + i * 0.145f + 0.0725f;
                d = Mathf.Max(d, -RoundedBoxSdf(u, v, cx, 0.80f, 0.013f, 0.10f, 0.013f));
            }
            d = Mathf.Max(d, -RoundedBoxSdf(u, v, 0.47f, 0.655f, 0.30f, 0.012f, 0.012f));
            return d;
        }

        private static float CircleSdf(float u, float v, float cx, float cy, float r)
        {
            float dx = u - cx, dy = v - cy;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        private static float RoundedBoxSdf(float u, float v,
            float cx, float cy, float halfW, float halfH, float radius)
        {
            float qx = Mathf.Abs(u - cx) - (halfW - radius);
            float qy = Mathf.Abs(v - cy) - (halfH - radius);
            float ax = Mathf.Max(qx, 0f), ay = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ax * ax + ay * ay)
                + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        // ------------------------------------------------------------------ helpers

        private static Image AddSlicedImage(RectTransform rt, Sprite sprite, Color color, bool raycast)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        private static Image AddPlainImage(RectTransform rt, Sprite sprite, Color color)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }
    }
}
