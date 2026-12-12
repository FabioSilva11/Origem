using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

namespace Origem.HudMobile.WeaponHud
{
    /// <summary>
    /// Fase 4 (Frente 2 — lógica troca/desarmar): estado LÓGICO do card de
    /// armas (contrato do COORDENACAO4.md), sem nenhuma dependência de
    /// Unity/template — quem executa de verdade no personagem é o
    /// <see cref="WeaponHudUpdater"/>, que escuta <see cref="Changed"/>.
    ///
    /// MODELO (pedido do Fabio): o card tem 1 principal + 2 secundárias +
    /// punho. O resto das armas vive só na mochila
    /// (<see cref="StoredWeaponIndices"/>). Índices do loadout do template:
    /// 0 Rifle, 1 Pistola, 2 Escopeta, 3 Lança-granadas.
    /// Padrão: principal Rifle (0), secundárias {Escopeta (2), Pistola (1)}
    /// nessa ordem (como na referência ref-card-armas.jpg: fuzil grande,
    /// embaixo escopeta, pistola e punho); a Lança-granadas (3) começa
    /// guardada na mochila.
    ///
    /// FOTO ÚNICA: quem precisa de principal + secundárias + punho juntos
    /// (montar card/fileira/mochila) deve ler <see cref="Current"/> UMA vez
    /// e usar a <see cref="CardSnapshot"/> devolvida — nunca misturar
    /// leituras separadas, que poderiam combinar principal de um estado
    /// com secundárias/punho de outro se algo mudar no meio. As
    /// propriedades individuais continuam existindo e delegam à mesma
    /// foto, então também nunca expõem arma duplicada/fora do loadout.
    ///
    /// AUTORREPARO: a invariante é principal e secundárias = 3 armas
    /// distintas dentro do loadout (a 4ª fica na mochila). Toda leitura e
    /// toda ação a verificam antes; se algo externo corromper os campos
    /// (duplicada/fora do intervalo), o reparo preserva as posições
    /// válidas na ordem principal → secundária 0 → secundária 1, completa
    /// as vagas com armas ainda não usadas (preferindo o padrão do slot)
    /// e preserva armado/punho — nunca duplica arma no card nem some com
    /// uma: a que sobra é exatamente a guardada. Reparo que muda a foto
    /// dispara <see cref="Changed"/> uma única vez (na ação, coalescido
    /// com a própria ação num evento só); reparo só de forma (array
    /// longo com os mesmos valores) não muda a foto e não dispara —
    /// disparar reafirmaria o estado e reexecutaria o equipar à toa.
    /// Flags internas de notificação também se autocuram: rodada em
    /// curso sem pin (ou pin sem rodada) é corrupção externa e é
    /// desligada na próxima leitura/ação, em vez de engolir todo
    /// evento futuro ou fixar <see cref="Current"/> numa foto velha;
    /// dentro da rodada, pin e flags são reafirmados antes de cada
    /// handler, para a corrupção de um não vazar para o próximo — e a
    /// assinatura de cada handler é conferida cruzando lista viva e
    /// token (token capturado restaurado se o dicionário foi anulado/
    /// limpo no meio; handler reposto na lista se ela foi anulada/
    /// encurtada, pois desassinar de verdade tira lista e token
    /// juntos; dicionários dos dois eventos aliasados num objeto só
    /// são separados pela chave, e entrada de tipo estranho ao
    /// evento é podada, em vez de lançar em toda rodada seguinte),
    /// para a mesma corrupção não ressuscitar handler
    /// removido nem silenciar quem continua assinado.
    ///
    /// SEMÂNTICA DAS AÇÕES:
    /// - <see cref="SelectSecondary"/>: a secundária TOMA o lugar da
    ///   principal e a principal vai para o slot dela (troca de posições de
    ///   verdade) e o personagem fica armado com a nova principal.
    /// - <see cref="SelectFist"/>: desarma (só mãos). As posições do card
    ///   não mudam — a principal continua sendo a principal, só não está
    ///   equipada.
    /// - <see cref="SelectPrincipal"/>: (re)arma com a principal.
    /// - <see cref="EquipFromBackpack"/>: arma guardada entra no slot do
    ///   card indicado (0 principal, 1/2 secundárias) e a arma deslocada
    ///   vai para a mochila. Entrar como principal também (re)arma; entrar
    ///   como secundária não muda o estado armado/desarmado. Se a arma já
    ///   estiver no card, vira a troca equivalente (ex.: secundária para o
    ///   slot 0 = <see cref="SelectSecondary"/>; principal para slot 1/2 =
    ///   troca com aquela secundária e arma com a nova principal).
    ///
    /// <see cref="Changed"/> dispara UMA vez por mudança real de estado
    /// (posições do card ou armado/punho): reafirmar o estado atual
    /// (punho já ativo, principal já armada, arma já no slot, reset já no
    /// padrão) NÃO dispara — sem isso cada toque repetido reexecutava
    /// equipar/desarmar no updater (RPC, esconder/mostrar arma, timers).
    /// Assinar o mesmo handler duas vezes também não duplica a chamada
    /// (nem muda a ordem de chamada), ação feita de dentro de um handler
    /// é coalescida numa notificação final única — só se o estado final
    /// diferir do já notificado —, handler que lança exceção não impede
    /// os demais de receberem o evento (a primeira exceção é relançada
    /// depois que todos foram chamados) e handler desassinado durante o
    /// disparo não é chamado naquela rodada.
    /// Quem precisa do estado exato da rodada (sem reler e enxergar uma
    /// mutação feita por outro handler no meio dela) assina
    /// <see cref="SnapshotChanged"/>: recebe a foto imutável notificada,
    /// na mesma rodada/coalescência de <see cref="Changed"/> (antes dele).
    /// E reler também é seguro: durante uma rodada,
    /// <see cref="Current"/> (e todas as propriedades que delegam a ele)
    /// devolve a foto DA RODADA, não os campos vivos — se um handler
    /// trocar a arma no meio (ex.: punho → pistola), os handlers
    /// seguintes ainda veem o estado notificado, sem mistura
    /// principal-de-um/secundária-de-outro nem equipar a pistola duas
    /// vezes (uma na rodada do punho lendo o estado novo, outra na
    /// final); a troca chega na rodada final coalescida. Quem, dentro
    /// de um handler, acabou de agir e precisa do estado vivo pós-ação
    /// lê <see cref="LatestSnapshot"/>; fora de rodada os dois são
    /// idênticos. Assinar durante uma rodada não chama o handler nela
    /// (só nas seguintes): quem assina deve ler <see cref="Current"/>
    /// logo após assinar para nascer sincronizado.
    /// Deriva do template sem mudança do card (respawn, arma escondida,
    /// punho recolocado) continua coberta pelo poll/EnforceCardState do
    /// updater, não por evento reafirmado.
    /// EVENTO ≠ EQUIPAR: a notificação é de mudança do CARD, não só da
    /// arma na mão — troca só de secundária (ex.: guardada entrando num
    /// slot de baixo, secundárias trocando de lugar) ou reparo que só
    /// mexe numa secundária notifica para a UI remontar, com a equipada
    /// intacta. Quem equipa no personagem deve comparar a foto nova com
    /// a última APLICADA (<see cref="CardSnapshot.HasSameEquippedAs"/>)
    /// e só equipar/desarmar quando <see cref="CardSnapshot.EquippedIndex"/>
    /// mudar — equipar a cada evento reequipa a principal (ex.: a
    /// pistola) à toa. E assine UM dos dois eventos para essa lógica:
    /// <see cref="SnapshotChanged"/> e <see cref="Changed"/> são a mesma
    /// rodada, então equipar nos dois também duplica o equip.
    /// Ação inválida (slot/índice fora do intervalo) é ignorada em
    /// silêncio, sem evento e sem tocar no estado — mas o autorreparo
    /// roda antes da validação, como em toda ação: se os campos estavam
    /// corrompidos, o reparo acontece (e notifica uma vez) mesmo com o
    /// toque inválido, em vez de a duplicada sobreviver até a próxima
    /// leitura. Só deve ser chamado da thread principal.
    /// </summary>
    public static class WeaponCardState
    {
        /// <summary>Armas do loadout do template (0..3).</summary>
        public const int WeaponCount = 4;

        /// <summary>Índice do Rifle (fuzil) no loadout do template.</summary>
        public const int RifleIndex = 0;
        /// <summary>Índice da Pistola no loadout do template.</summary>
        public const int PistolIndex = 1;
        /// <summary>Índice da Escopeta no loadout do template.</summary>
        public const int ShotgunIndex = 2;
        /// <summary>Índice da Lança-granadas no loadout do template.</summary>
        public const int GrenadeLauncherIndex = 3;

        /// <summary>Slot da principal no card (targetSlot do EquipFromBackpack).</summary>
        public const int SlotPrincipal = 0;
        /// <summary>Primeira secundária (targetSlot 1).</summary>
        public const int SlotSecondary0 = 1;
        /// <summary>Segunda secundária (targetSlot 2).</summary>
        public const int SlotSecondary1 = 2;

        // Padrão de cada posição (também a preferência do autorreparo).
        private const int DefaultPrincipal = RifleIndex;
        private const int DefaultSecondary0 = ShotgunIndex;
        private const int DefaultSecondary1 = PistolIndex;

        private static int s_PrincipalIndex = DefaultPrincipal;
        // Não-readonly de propósito: o autorreparo recria o array se ele
        // for anulado/encurtado/alongado por corrupção externa.
        private static int[] s_SecondaryIndices =
            { DefaultSecondary0, DefaultSecondary1 };
        private static bool s_IsArmed = true;

        private static Action s_Changed;
        private static Action<CardSnapshot> s_SnapshotChanged;
        // Token de cada assinatura VIGENTE (chave = handler): a rodada
        // captura os tokens no início e só chama quem continua com o
        // MESMO objeto — desassinar e reassinar no meio da rodada gera
        // token novo, então o handler pulado não volta a ser chamado
        // nela (presença na lista, sozinha, não distinguia os dois
        // casos). Token-objeto, não contador: contador corrompido (ou
        // estourado) podia voltar a um valor já capturado e a
        // reassinalatura herdava a versão da rodada, sendo chamada
        // nela; objeto novo nunca é idêntico a um capturado. Entrada
        // sai junto com a desassinatura: nada retém handler além da
        // própria assinatura. Não-readonly: dicionário anulado por
        // corrupção externa é recriado no próximo uso (EnsureVersions),
        // em vez de NullReference em toda assinatura/notificação.
        private static Dictionary<Delegate, object> s_ChangedVersions =
            new Dictionary<Delegate, object>();
        private static Dictionary<Delegate, object>
            s_SnapshotChangedVersions = new Dictionary<Delegate, object>();
        private static bool s_Notifying;
        private static bool s_PendingNotify;
        // Foto da rodada em andamento: enquanto s_HasNotified, Current
        // devolve ela (pin), não os campos vivos — ver doc da classe.
        private static CardSnapshot s_NotifiedSnapshot;
        private static bool s_HasNotified;

        /// <summary>
        /// Foto imutável e consistente do card inteiro num instante:
        /// principal + 2 secundárias + punho/armado (e, por derivação, a
        /// única arma guardada). Só é entregue já autorreparada — as 3
        /// posições são sempre armas distintas dentro do loadout. Ler
        /// <see cref="Current"/> uma vez e passar a foto adiante garante
        /// que card, fileira e mochila nascem do mesmo estado.
        /// </summary>
        public readonly struct CardSnapshot : IEquatable<CardSnapshot>
        {
            // Campos guardam valor XOR padrão do slot: assim até um
            // default(CardSnapshot) (campos zerados, sem passar pelo
            // construtor) é o card padrão válido (Rifle/Escopeta/Pistola,
            // armado, Lança-granadas guardada), nunca 0/0/0 duplicado.
            private readonly int m_PrincipalXor;
            private readonly int m_Secondary0Xor;
            private readonly int m_Secondary1Xor;
            private readonly bool m_Disarmed;

            internal CardSnapshot(int principalIndex, int secondary0Index,
                int secondary1Index, bool isArmed)
            {
                m_PrincipalXor = principalIndex ^ DefaultPrincipal;
                m_Secondary0Xor = secondary0Index ^ DefaultSecondary0;
                m_Secondary1Xor = secondary1Index ^ DefaultSecondary1;
                m_Disarmed = !isArmed;
            }

            /// <summary>Arma principal do card (equipada se armado).</summary>
            public int PrincipalIndex => m_PrincipalXor ^ DefaultPrincipal;

            /// <summary>Secundária do slot de baixo 0.</summary>
            public int Secondary0Index => m_Secondary0Xor ^ DefaultSecondary0;

            /// <summary>Secundária do slot de baixo 1.</summary>
            public int Secondary1Index => m_Secondary1Xor ^ DefaultSecondary1;

            /// <summary>false = punho selecionado, personagem desarmado.</summary>
            public bool IsArmed => !m_Disarmed;

            /// <summary>
            /// true se as 3 posições são armas distintas dentro do loadout
            /// (logo a 4ª é exatamente a guardada). Fotos de
            /// <see cref="Current"/>/<see cref="SnapshotChanged"/> e o
            /// default são sempre válidas; só foto interna pré-reparo não.
            /// </summary>
            public bool IsValid =>
                (uint)PrincipalIndex < WeaponCount &&
                (uint)Secondary0Index < WeaponCount &&
                (uint)Secondary1Index < WeaponCount &&
                PrincipalIndex != Secondary0Index &&
                PrincipalIndex != Secondary1Index &&
                Secondary0Index != Secondary1Index;

            /// <summary>true = punho ativo (só mãos, principal guardada no card).</summary>
            public bool IsFist => !IsArmed;

            /// <summary>Arma na mão: a principal, ou -1 de punho.</summary>
            public int EquippedIndex => IsArmed ? PrincipalIndex : -1;

            /// <summary>
            /// true se a arma na mão é a mesma de
            /// <paramref name="other"/> (mesma principal armada, ou
            /// punho nos dois — mesmo com principais diferentes no
            /// card). É o teste anti-equip-duplo do updater: guardar a
            /// última foto aplicada e, a cada notificação, só
            /// equipar/desarmar no personagem se isto for false; mudança
            /// só de secundária/guardada devolve true e só pede remontar
            /// a UI. Foto inválida de qualquer lado devolve false: sem
            /// o teste de validade, uma foto interna pré-reparo armada
            /// com principal -1 teria EquippedIndex -1 e passaria por
            /// "mesmo punho", pulando um equip/desarmar de verdade —
            /// na dúvida, equipar (nunca pular). Não semear a "última
            /// aplicada" com default(CardSnapshot) para pular o
            /// primeiro equip: a primeira aplicação (e respawn/deriva
            /// do template) é sempre feita, fora deste teste.
            /// </summary>
            public bool HasSameEquippedAs(CardSnapshot other) =>
                IsValid && other.IsValid &&
                EquippedIndex == other.EquippedIndex;

            /// <summary>
            /// A única arma fora do card (só mochila). Numa foto válida é
            /// sempre exatamente uma; -1 só numa foto interna pré-reparo.
            /// </summary>
            public int StoredWeaponIndex
            {
                get
                {
                    if (!IsValid) return -1;
                    for (int i = 0; i < WeaponCount; i++)
                        if (i != PrincipalIndex && i != Secondary0Index &&
                            i != Secondary1Index)
                            return i;
                    return -1;
                }
            }

            /// <summary>Secundária de índice 0/1 (NÃO é o slot do card
            /// 1/2 de <see cref="WeaponAtSlot"/>); -1 se inválido.</summary>
            public int GetSecondary(int slot) =>
                slot == 0 ? Secondary0Index :
                slot == 1 ? Secondary1Index : -1;

            /// <summary>
            /// Arma do slot do card (0 principal, 1/2 secundárias);
            /// -1 se o slot é inválido. Nunca devolve a guardada.
            /// </summary>
            public int WeaponAtSlot(int slot) =>
                slot == SlotPrincipal ? PrincipalIndex :
                slot == SlotSecondary0 ? Secondary0Index :
                slot == SlotSecondary1 ? Secondary1Index : -1;

            /// <summary>
            /// Slot do card onde a arma está: 0 principal, 1/2
            /// secundárias, -1 guardada na mochila (ou índice inválido).
            /// </summary>
            public int SlotOf(int weaponIndex)
            {
                if (weaponIndex < 0 || weaponIndex >= WeaponCount) return -1;
                if (weaponIndex == PrincipalIndex) return SlotPrincipal;
                if (weaponIndex == Secondary0Index) return SlotSecondary0;
                if (weaponIndex == Secondary1Index) return SlotSecondary1;
                return -1;
            }

            /// <summary>true se a arma está no card (principal ou secundária).</summary>
            public bool IsInCard(int weaponIndex) => SlotOf(weaponIndex) >= 0;

            public bool Equals(CardSnapshot other) =>
                PrincipalIndex == other.PrincipalIndex &&
                Secondary0Index == other.Secondary0Index &&
                Secondary1Index == other.Secondary1Index &&
                IsArmed == other.IsArmed;

            public override bool Equals(object obj) =>
                obj is CardSnapshot other && Equals(other);

            public override int GetHashCode() =>
                ((PrincipalIndex * WeaponCount + Secondary0Index) *
                    WeaponCount + Secondary1Index) * 2 + (IsArmed ? 1 : 0);

            public static bool operator ==(CardSnapshot a, CardSnapshot b) =>
                a.Equals(b);

            public static bool operator !=(CardSnapshot a, CardSnapshot b) =>
                !a.Equals(b);

            public override string ToString() =>
                "principal=" + PrincipalIndex +
                " sec=[" + Secondary0Index + "," + Secondary1Index + "]" +
                " armed=" + IsArmed + " stored=" + StoredWeaponIndex;
        }

        /// <summary>
        /// Dispara uma vez por mudança real de estado (ver doc da classe).
        /// Assinatura repetida do mesmo handler é deduplicada aqui, então
        /// OnEnable sem OnDisable (ou "-=; +=") nunca chama o handler 2x
        /// pelo mesmo evento nem muda a ordem entre handlers.
        /// </summary>
        public static event Action Changed
        {
            add
            {
                EnsureVersions();
                s_Changed = AddDeduped(s_Changed, value, s_ChangedVersions);
            }
            remove
            {
                EnsureVersions();
                s_Changed = RemoveEach(s_Changed, value, s_ChangedVersions);
            }
        }

        /// <summary>
        /// Mesma rodada de <see cref="Changed"/>, mas entregando a foto
        /// imutável daquele estado (dispara antes de <see cref="Changed"/>).
        /// É a assinatura preferida para montar card/fileira/mochila: o
        /// handler não relê o estado, então uma mutação reentrante de outro
        /// handler não mistura estados — ela chega na rodada final
        /// coalescida, com a foto dela. Mesma deduplicação de assinatura.
        /// </summary>
        public static event Action<CardSnapshot> SnapshotChanged
        {
            add
            {
                EnsureVersions();
                s_SnapshotChanged = AddDeduped(s_SnapshotChanged, value,
                    s_SnapshotChangedVersions);
            }
            remove
            {
                EnsureVersions();
                s_SnapshotChanged = RemoveEach(s_SnapshotChanged, value,
                    s_SnapshotChangedVersions);
            }
        }

        // Dicionário de tokens anulado por corrupção externa é
        // recriado vazio: quem está na lista ganha token novo na
        // próxima assinatura/rodada (AddDeduped/CaptureVersions), em
        // vez de NullReference derrubar assinatura e notificação.
        // Os dois dicionários ALIASADOS (um campo apontando para o
        // dicionário do outro evento — os dois têm o mesmo tipo, um
        // único campo mexido basta) também são desfeitos aqui: sem
        // isso, a reposição de handlers (RestoreMissingHandlers)
        // tentava combinar Action com Action<CardSnapshot> e lançava
        // ArgumentException em TODA rodada/assinatura seguinte, para
        // sempre — estado mudava, ninguém era avisado e a ação ainda
        // explodia no chamador. Separar é seguro porque a chave diz
        // de que evento é: Action<CardSnapshot> é do SnapshotChanged,
        // Action é do Changed, e qualquer outro tipo de delegate não
        // pertence a nenhum dos dois e é descartado. Token do evento
        // cujo dicionário foi sobrescrito se perdeu, mas lista +
        // token capturado da rodada o restauram (Dispatch/
        // CaptureVersions), como no dicionário anulado.
        private static void EnsureVersions()
        {
            if (s_ChangedVersions == null)
                s_ChangedVersions = new Dictionary<Delegate, object>();
            if (s_SnapshotChangedVersions == null)
                s_SnapshotChangedVersions =
                    new Dictionary<Delegate, object>();
            if (!ReferenceEquals(s_ChangedVersions,
                    s_SnapshotChangedVersions))
                return;
            var changed = new Dictionary<Delegate, object>();
            var snapshot = new Dictionary<Delegate, object>();
            foreach (KeyValuePair<Delegate, object> entry in
                s_ChangedVersions)
                if (entry.Key is Action<CardSnapshot>)
                    snapshot[entry.Key] = entry.Value;
                else if (entry.Key is Action)
                    changed[entry.Key] = entry.Value;
            s_ChangedVersions = changed;
            s_SnapshotChangedVersions = snapshot;
        }

        // Flags de notificação inconsistentes = corrupção externa:
        // legitimamente, código do usuário só observa as duas ligadas
        // (dentro de um handler, com o pin válido) ou as duas
        // desligadas (fora de rodada) — os instantes intermediários
        // do NotifyIfChanged não chamam código de usuário. Uma só
        // ligada é dano: s_Notifying sozinho engolia todo evento
        // futuro (ação mudava o estado, ninguém era avisado, o
        // updater nunca equipava/desarmava) e s_HasNotified sozinho
        // fixava Current numa foto velha para sempre (nem ação
        // reafirmando o estado limpava o pin). Cura: desliga tudo —
        // a ação/leitura em curso prossegue e notifica normalmente.
        // Pendente sem rodada em curso também é dano e sai junto.
        // As duas ligadas fora de rodada é indistinguível de handler
        // legítimo e fica como está (mesma fronteira de lista+tokens
        // corrompidos em sincronia).
        private static void HealNotificationFlags()
        {
            if (s_Notifying == s_HasNotified)
            {
                if (!s_Notifying) s_PendingNotify = false;
                return;
            }
            s_Notifying = false;
            s_HasNotified = false;
            s_PendingNotify = false;
        }

        // Assinatura deduplicada handler a handler: um delegate multicast
        // assinado 2x (ou com handler já assinado) também não duplica.
        // Handler que entra de verdade ganha versão nova de assinatura;
        // reassinar quem já estava não muda a versão (nem a ordem) —
        // exceto se a versão se perdeu (lista e versões dessincronizadas
        // por corrupção externa, mesma classe de dano que o autorreparo
        // trata nos campos): aí reassinar FORA de rodada restaura a
        // versão, senão uma lista anulada depois apagava o handler sem
        // token para repô-lo. DURANTE uma rodada, porém, recarimbar
        // quem já estava assinado trocava o token capturado e o
        // Dispatch o pulava como se tivesse desassinado+reassinado —
        // reassinar (dedup, sem desassinar) silenciava justamente o
        // handler que continuava assinado, e a mudança da rodada
        // (punho/principal) nunca chegava a ele. Na rodada o token
        // perdido é restaurado pelo próprio Dispatch a partir do
        // capturado; quem entrou durante a rodada e perdeu o token
        // antes de ser capturado é recarimbado no CaptureVersions da
        // rodada seguinte. Uma flag de rodada ligada basta para não
        // recarimbar: rodada legítima tem as duas, e uma só ligada é
        // corrupção que o Dispatch reafirma antes do próximo handler.
        private static T AddDeduped<T>(T current, T value,
            Dictionary<Delegate, object> versions) where T : Delegate
        {
            if (value != null)
                foreach (Delegate handler in value.GetInvocationList())
                    if (current == null ||
                        Array.IndexOf(current.GetInvocationList(), handler) < 0)
                    {
                        current = (T)Delegate.Combine(current, handler);
                        versions[handler] = new object();
                    }
                    else if (!versions.ContainsKey(handler) &&
                        !s_Notifying && !s_HasNotified)
                        versions[handler] = new object();
            return RestoreMissingHandlers(current, versions);
        }

        // Lista e tokens são registros redundantes um do outro, e a
        // cura vale nos dois sentidos: token perdido com handler na
        // lista é recarimbado (AddDeduped/CaptureVersions/Dispatch) e
        // handler fora da lista com token vivo é REPOSTO na lista —
        // desassinar de verdade tira os dois juntos (RemoveEach),
        // então token sem lista só nasce de corrupção externa (lista
        // anulada/encurtada, ex.: um handler mexendo no campo no meio
        // da rodada). Podar esses tokens, como antes, destruía a
        // única prova da assinatura: um único handler anulando a
        // lista silenciava TODOS os assinantes para sempre (updater
        // nunca mais equipava/desarmava por evento, UI nunca remontava),
        // sem erro nenhum. Repor em toda assinatura/desassinatura
        // (inclusive "+= null"/"-= null") e no início de cada rodada,
        // antes de capturar as listas; no meio da rodada o Dispatch
        // repõe quem sumiu da lista viva com o token capturado
        // intacto, ainda nesta rodada. Quem sobreviveu na lista mantém
        // a posição; repostos entram no fim, na ordem do dicionário
        // (lista inteira anulada: ordem de assinatura na prática, sem
        // garantia formal). Reter o handler no token é o preço do
        // registro — desassinar continua soltando os dois.
        private static T RestoreMissingHandlers<T>(T current,
            Dictionary<Delegate, object> versions) where T : Delegate
        {
            if (versions.Count == 0) return current;
            // Entrada de tipo estranho ao evento (dicionário trocado
            // por um poluído, sem aliasar os dois campos — esse caso
            // o EnsureVersions separa antes): nunca foi assinatura
            // deste evento e combiná-la lançaria ArgumentException
            // em toda rodada/assinatura, para sempre. Podar em vez
            // de combinar; quem é deste evento segue o caminho normal.
            List<Delegate> foreign = null;
            foreach (Delegate handler in versions.Keys)
                if (!(handler is T))
                    (foreign ?? (foreign = new List<Delegate>()))
                        .Add(handler);
            if (foreign != null)
                foreach (Delegate handler in foreign)
                    versions.Remove(handler);
            Delegate[] live = current?.GetInvocationList();
            foreach (Delegate handler in versions.Keys)
                if (live == null || Array.IndexOf(live, handler) < 0)
                    current = (T)Delegate.Combine(current, handler);
            return current;
        }

        // Remove handler a handler (espelho do AddDeduped): remover um
        // multicast cujos handlers não são contíguos na lista também
        // desassina todos, em vez de virar no-op silencioso. Remove
        // TODAS as ocorrências de cada handler: lista duplicada por
        // corrupção externa (H+H) desassinada uma vez não pode deixar
        // a outra ocorrência ressuscitando na rodada seguinte. A versão
        // sai junto: reassinar depois é assinatura nova, com versão
        // nova — nunca confunde com a capturada por uma rodada em curso.
        // O token sai mesmo se a lista já estava anulada/encurtada por
        // corrupção: desassinar nesse estado tem que valer, senão a
        // reposição final (RestoreMissingHandlers, que devolve à lista
        // quem tem token vivo) ressuscitaria justamente quem acabou de
        // sair — e só ele: os demais assinantes que a corrupção tirou
        // da lista voltam nela aqui mesmo.
        private static T RemoveEach<T>(T current, T value,
            Dictionary<Delegate, object> versions) where T : Delegate
        {
            if (value != null)
                foreach (Delegate handler in value.GetInvocationList())
                {
                    while (current != null &&
                        Array.IndexOf(current.GetInvocationList(), handler) >= 0)
                        current = (T)Delegate.Remove(current, handler);
                    versions.Remove(handler);
                }
            return RestoreMissingHandlers(current, versions);
        }

        /// <summary>Secundária crua do slot 0/1; -1 se o array está
        /// anulado/curto demais (corrupção externa, pré-reparo).</summary>
        private static int RawSecondary(int slot) =>
            s_SecondaryIndices != null && slot < s_SecondaryIndices.Length
                ? s_SecondaryIndices[slot]
                : -1;

        /// <summary>Foto crua dos campos, sem autorreparo (uso interno).
        /// Nunca lança, mesmo com o array de secundárias corrompido.</summary>
        private static CardSnapshot CaptureRaw() => new CardSnapshot(
            s_PrincipalIndex, RawSecondary(0), RawSecondary(1), s_IsArmed);

        /// <summary>
        /// Autorreparo sem duplicar (ver doc da classe): preserva a
        /// primeira ocorrência válida de cada arma na ordem principal →
        /// secundária 0 → secundária 1 e completa as vagas com armas não
        /// usadas, preferindo o padrão do slot. Armado/punho intacto.
        /// Devolve true só se algo mudou. Sem alocação (máscara de bits),
        /// porque roda em toda leitura.
        /// </summary>
        private static bool RepairIfInconsistent()
        {
            // Forma do array também é invariante: anulado/curto/longo é
            // recriado com exatamente 2 slots (um array longo aceitaria
            // um "slot 2" fantasma em SelectSecondary).
            bool shapeBad = s_SecondaryIndices == null ||
                s_SecondaryIndices.Length != 2;
            int usedMask = 0;
            int principal = KeepIfValid(s_PrincipalIndex, ref usedMask);
            int secondary0 = KeepIfValid(RawSecondary(0), ref usedMask);
            int secondary1 = KeepIfValid(RawSecondary(1), ref usedMask);
            if (!shapeBad && principal >= 0 && secondary0 >= 0 &&
                secondary1 >= 0)
                return false;

            principal = FillIfMissing(principal, DefaultPrincipal, ref usedMask);
            secondary0 = FillIfMissing(secondary0, DefaultSecondary0, ref usedMask);
            secondary1 = FillIfMissing(secondary1, DefaultSecondary1, ref usedMask);
            s_PrincipalIndex = principal;
            if (shapeBad) s_SecondaryIndices = new int[2];
            s_SecondaryIndices[0] = secondary0;
            s_SecondaryIndices[1] = secondary1;
            return true;
        }

        private static int KeepIfValid(int weaponIndex, ref int usedMask)
        {
            if (weaponIndex < 0 || weaponIndex >= WeaponCount) return -1;
            int bit = 1 << weaponIndex;
            if ((usedMask & bit) != 0) return -1;
            usedMask |= bit;
            return weaponIndex;
        }

        private static int FillIfMissing(int current, int preferred,
            ref int usedMask)
        {
            if (current >= 0) return current;
            int pick = preferred;
            if ((usedMask & (1 << pick)) != 0)
            {
                pick = 0;
                while ((usedMask & (1 << pick)) != 0) pick++;
            }
            usedMask |= 1 << pick;
            return pick;
        }

        /// <summary>
        /// Notifica só se o estado mudou em relação a
        /// <paramref name="before"/>. Reentrância (handler que mexe no
        /// card) não aninha eventos: marca pendente e o laço externo emite
        /// no máximo uma notificação extra por estado final distinto do
        /// último já notificado. Cada handler da rodada é chamado no
        /// máximo uma vez; quem se desassina no meio da rodada é pulado;
        /// exceção de um handler não rouba o evento dos demais — a
        /// primeira é relançada ao fim, depois de entregar também o
        /// estado final coalescido.
        /// </summary>
        private static void NotifyIfChanged(CardSnapshot before)
        {
            // Antes até da comparação: reafirmação sem mudança também
            // cura flag presa/pin órfão, senão ele sobrevivia a
            // quantos toques repetidos viessem. Reentrante legítimo
            // (as duas flags ligadas) não é tocado.
            HealNotificationFlags();
            if (CaptureRaw().Equals(before)) return;
            if (s_Notifying)
            {
                s_PendingNotify = true;
                return;
            }
            s_Notifying = true;
            ExceptionDispatchInfo firstError = null;
            try
            {
                CardSnapshot notified = default;
                bool firstRound = true;
                while (true)
                {
                    s_PendingNotify = false;
                    // Repara antes de fotografar a rodada: mutação
                    // reentrante (ou corrupção) nunca é notificada com
                    // arma duplicada/fora do loadout.
                    RepairIfInconsistent();
                    CardSnapshot round = CaptureRaw();
                    // Rodada extra só se o estado final diferir do já
                    // notificado: mutação reentrante que voltou ao
                    // mesmo estado não redispara evento à toa.
                    if (!firstRound && round.Equals(notified)) break;
                    firstRound = false;
                    notified = round;
                    // Pin da rodada: Current/propriedades devolvem esta
                    // foto até a rodada acabar, mesmo se um handler
                    // trocar a arma no meio — a troca só aparece na
                    // rodada final coalescida abaixo.
                    s_NotifiedSnapshot = notified;
                    s_HasNotified = true;
                    // As DUAS listas (e as versões de assinatura) são
                    // capturadas antes de disparar qualquer uma: assinar
                    // Changed de dentro de um handler de SnapshotChanged
                    // é assinar DURANTE a rodada, então só entra na
                    // próxima — capturar a lista de Changed só na hora
                    // dela chamava o recém-assinado nesta rodada.
                    // Lista anulada/encurtada por corrupção (fora da
                    // rodada ou na rodada anterior) é reconstruída dos
                    // tokens ANTES de capturar: assinante com token
                    // vivo recebe esta rodada, em vez de sumir em
                    // silêncio para sempre.
                    EnsureVersions();
                    s_SnapshotChanged = RestoreMissingHandlers(
                        s_SnapshotChanged, s_SnapshotChangedVersions);
                    s_Changed = RestoreMissingHandlers(
                        s_Changed, s_ChangedVersions);
                    Delegate[] snapshotHandlers =
                        s_SnapshotChanged?.GetInvocationList();
                    Delegate[] changedHandlers =
                        s_Changed?.GetInvocationList();
                    object[] snapshotVersions = CaptureVersions(
                        snapshotHandlers, s_SnapshotChangedVersions);
                    object[] changedVersions = CaptureVersions(
                        changedHandlers, s_ChangedVersions);
                    CardSnapshot roundSnapshot = notified;
                    // Foto primeiro: quem monta UI dela não relê estado.
                    Dispatch(snapshotHandlers, snapshotVersions, true,
                        roundSnapshot,
                        handler => ((Action<CardSnapshot>)handler)(
                            roundSnapshot),
                        ref firstError);
                    Dispatch(changedHandlers, changedVersions, false,
                        roundSnapshot,
                        handler => ((Action)handler)(), ref firstError);
                    // Só sai com o estado vivo igual ao notificado e
                    // íntegro. Sem o teste de igualdade, mudança feita
                    // por handler fora das ações (campos mexidos
                    // direto, sem marcar pendente) era perdida em
                    // silêncio — ninguém equipava/desarmava o estado
                    // final — e corrupção feita no meio da rodada era
                    // devolvida como foto inválida por quem leu
                    // Current/LatestSnapshot disparando o reparo.
                    if (s_PendingNotify) continue;
                    if (CaptureRaw().Equals(notified) &&
                        !RepairIfInconsistent())
                        break;
                }
            }
            finally
            {
                s_Notifying = false;
                s_PendingNotify = false;
                s_HasNotified = false;
            }
            if (firstError != null) firstError.Throw();
        }

        // Versões de assinatura dos handlers da lista capturada, na
        // mesma ordem. Handler na lista sem versão (dessincronia por
        // corrupção externa) ganha versão aqui em vez de ser pulado
        // como fantasma mudo: ele ESTÁ assinado na lista capturada, e
        // desassinar no meio da rodada continua pulando (a versão
        // carimbada sai junto) e desassinar+reassinar também (versão
        // nova difere da capturada).
        private static object[] CaptureVersions(Delegate[] handlers,
            Dictionary<Delegate, object> versions)
        {
            if (handlers == null) return null;
            var captured = new object[handlers.Length];
            for (int i = 0; i < handlers.Length; i++)
            {
                object version;
                if (!versions.TryGetValue(handlers[i], out version))
                {
                    version = new object();
                    versions[handlers[i]] = version;
                }
                captured[i] = version;
            }
            return captured;
        }

        // Uma rodada de um evento: cada handler da foto da lista é
        // chamado no máximo uma vez — ocorrência duplicada na lista
        // (corrupção) é pulada por comparação direta com as anteriores
        // — e só se a assinatura capturada continua vigente, conferida
        // cruzando lista viva e token: desassinar tira os dois,
        // desassinar+reassinar troca o token, e sumir só da lista com
        // o token capturado intacto é corrupção da lista (anulada/
        // encurtada por um handler anterior), que repõe o handler na
        // lista viva e chama nesta rodada mesmo — tratar ausência da
        // lista como desassinatura deixava um handler silenciar todos
        // os seguintes, e os tokens podados na rodada seguinte tornavam
        // o silêncio permanente. Conferir só o token num dicionário
        // capturado no início da fase vazava corrupção de um handler
        // para os seguintes, dos dois lados: dicionário anulado no
        // meio da fase fazia a desassinatura seguinte escrever num
        // dicionário novo enquanto a conferência lia o velho, e o
        // handler removido era chamado mesmo assim; dicionário limpo
        // (ou anulado na fase de SnapshotChanged, antes da fase de
        // Changed começar) apagava o token de quem continuava
        // assinado, e ele perdia o evento em silêncio. Cruzando os
        // dois registros vivos: token ausente com o handler ainda na
        // lista é dano no dicionário e o token capturado é restaurado
        // nele antes de chamar — assim a desassinatura seguinte volta
        // a escrever onde a conferência lê; handler fora da lista com
        // o token capturado é dano na lista e ele é reposto nela.
        // Token presente mas diferente continua sendo
        // desassinar+reassinar: pulado nesta rodada, entra na próxima;
        // assinado durante a rodada não está na foto, então só entra
        // na próxima; exceção não rouba o evento dos demais (a
        // primeira é guardada e relançada pelo NotifyIfChanged ao fim).
        // Pin e flags da rodada são REAFIRMADOS antes de cada handler:
        // aqui a pilha sabe que está numa rodada, então corrupção de
        // um handler (pin trocado por foto válida-mas-errada ou
        // inválida, uma flag apagada) não vaza para o próximo — sem
        // isso o próximo lia Current da foto errada/viva misturada e,
        // ao agir, o HealNotificationFlags (que fora da rodada cura
        // desligando tudo) derrubava o pin e a ação aninhava uma
        // rodada, com o estado final entregue outra vez pelo laço
        // externo. Quem corrompe e age ele mesmo, antes do próximo
        // handler, continua indistinguível de ação fora de rodada.
        private static void Dispatch(Delegate[] handlers, object[] versions,
            bool snapshotEvent, CardSnapshot roundSnapshot,
            Action<Delegate> invoke, ref ExceptionDispatchInfo firstError)
        {
            if (handlers == null) return;
            for (int i = 0; i < handlers.Length; i++)
            {
                bool duplicate = false;
                for (int j = 0; j < i; j++)
                    if (handlers[j].Equals(handlers[i]))
                    {
                        duplicate = true;
                        break;
                    }
                if (duplicate) continue;
                // Assinatura conferida no estado vivo, não no
                // dicionário capturado no início da fase (ver acima):
                // sem token e fora da lista = desassinado, pula; na
                // lista sem token = dicionário anulado/limpo no meio
                // da rodada, restaura o token capturado e chama; com
                // token diferente = desassinado e reassinado, pula;
                // fora da lista com o token capturado = lista
                // anulada/encurtada por corrupção, repõe o handler
                // na lista viva e chama.
                EnsureVersions();
                Dictionary<Delegate, object> liveVersions = snapshotEvent
                    ? s_SnapshotChangedVersions
                    : s_ChangedVersions;
                Delegate[] live = snapshotEvent
                    ? s_SnapshotChanged?.GetInvocationList()
                    : s_Changed?.GetInvocationList();
                bool inLiveList = live != null &&
                    Array.IndexOf(live, handlers[i]) >= 0;
                object currentVersion;
                if (!liveVersions.TryGetValue(handlers[i],
                        out currentVersion))
                {
                    if (!inLiveList) continue;
                    liveVersions[handlers[i]] = versions[i];
                }
                else if (!ReferenceEquals(currentVersion, versions[i]))
                    continue;
                else if (!inLiveList)
                {
                    // Repõe TODOS os capturados que sumiram da lista
                    // com token intacto, na ordem da foto — não só o
                    // da vez: quem anulou a lista já tinha sido
                    // chamado e, reposto sozinho no início da rodada
                    // seguinte, iria para o fim, rotacionando a ordem
                    // de chamada dos assinantes. Capturado que saiu
                    // de verdade (token ausente/trocado) não volta.
                    Delegate restored = snapshotEvent
                        ? (Delegate)s_SnapshotChanged
                        : s_Changed;
                    for (int j = 0; j < handlers.Length; j++)
                    {
                        object token;
                        if (!liveVersions.TryGetValue(handlers[j],
                                out token) ||
                            !ReferenceEquals(token, versions[j]))
                            continue;
                        Delegate[] now = restored?.GetInvocationList();
                        if (now == null ||
                            Array.IndexOf(now, handlers[j]) < 0)
                            restored = Delegate.Combine(restored,
                                handlers[j]);
                    }
                    if (snapshotEvent)
                        s_SnapshotChanged =
                            (Action<CardSnapshot>)restored;
                    else
                        s_Changed = (Action)restored;
                }
                s_Notifying = true;
                s_HasNotified = true;
                s_NotifiedSnapshot = roundSnapshot;
                try
                {
                    invoke(handlers[i]);
                }
                catch (Exception error)
                {
                    if (firstError == null)
                        firstError = ExceptionDispatchInfo.Capture(error);
                }
            }
        }

        /// <summary>
        /// true durante uma rodada de notificação (dentro de um handler
        /// de <see cref="Changed"/>/<see cref="SnapshotChanged"/>).
        /// Nesse intervalo <see cref="Current"/> está fixado na foto da
        /// rodada e <see cref="LatestSnapshot"/> é o estado vivo.
        /// </summary>
        public static bool IsNotifying
        {
            get
            {
                HealNotificationFlags();
                return s_Notifying;
            }
        }

        // Foto viva dos campos, autorreparada (reparo notifica/coalesce).
        private static CardSnapshot CaptureRepaired()
        {
            HealNotificationFlags();
            CardSnapshot before = CaptureRaw();
            if (!RepairIfInconsistent()) return before;
            NotifyIfChanged(before);
            return CaptureRaw();
        }

        /// <summary>
        /// A foto única e consistente do card (principal + 2 secundárias
        /// + punho/armado + guardada derivada). Autorrepara antes de
        /// entregar — se o reparo mudou a foto, dispara
        /// <see cref="Changed"/> uma vez e a foto devolvida já é o estado
        /// final pós-notificação (reparo só de forma, sem mudar a foto,
        /// não dispara: nada mudou p/ quem escuta).
        /// No estado normal (íntegro) é só leitura, sem evento, inclusive
        /// de dentro de um handler de <see cref="Changed"/>.
        /// Durante uma rodada de notificação devolve a foto DA RODADA
        /// (pin): todos os handlers enxergam o mesmo estado notificado,
        /// mesmo se um handler anterior trocou a arma no meio — a troca
        /// é entregue na rodada final coalescida, nunca misturada nesta.
        /// </summary>
        public static CardSnapshot Current
        {
            get
            {
                HealNotificationFlags();
                // Pin só vale íntegro: foto da rodada corrompida para
                // inválida (duplicada/fora do loadout) nunca é
                // entregue — cai para o estado vivo autorreparado,
                // que ao menos é uma foto válida.
                return s_HasNotified && s_NotifiedSnapshot.IsValid
                    ? s_NotifiedSnapshot
                    : CaptureRepaired();
            }
        }

        /// <summary>
        /// Estado vivo do card, ignorando o pin da rodada: dentro de um
        /// handler que acabou de agir (trocar/desarmar), é o estado
        /// pós-ação, enquanto <see cref="Current"/> ainda mostra a foto
        /// da rodada. Fora de rodada é idêntico a <see cref="Current"/>.
        /// As ações sempre operam sobre este estado vivo.
        /// </summary>
        public static CardSnapshot LatestSnapshot => CaptureRepaired();

        /// <summary>Índice da arma principal no loadout (padrão 0 = Rifle).</summary>
        public static int PrincipalIndex => Current.PrincipalIndex;

        /// <summary>
        /// Índices das 2 secundárias, na ordem dos slots de baixo do card
        /// (padrão {2 Escopeta, 1 Pistola}), tirados de uma foto única.
        /// Cópia defensiva: mexer no array devolvido não altera o estado.
        /// </summary>
        public static int[] SecondaryIndices
        {
            get
            {
                CardSnapshot foto = Current;
                return new[] { foto.Secondary0Index, foto.Secondary1Index };
            }
        }

        /// <summary>Secundária de índice 0/1 (NÃO é SlotSecondary0/1,
        /// que valem 1/2 no card); atalho sem alocar cópia. Índice
        /// inválido devolve -1, mas lê a foto antes: como toda
        /// leitura/ação, também autorrepara (e notifica uma vez se a
        /// foto mudou) em vez de deixar uma duplicada sobreviver só
        /// porque a consulta era inválida.</summary>
        public static int GetSecondary(int slot) =>
            Current.GetSecondary(slot);

        /// <summary>false = punho selecionado, personagem desarmado.</summary>
        public static bool IsArmed => Current.IsArmed;

        /// <summary>
        /// Armas fora do card (só mochila), em ordem crescente de índice.
        /// É sempre exatamente uma (3 das 4 estão no card); no padrão:
        /// {3} (Lança-granadas).
        /// </summary>
        public static int[] StoredWeaponIndices =>
            new[] { Current.StoredWeaponIndex };

        /// <summary>
        /// A única arma fora do card (a 4ª, só mochila), sem alocar array.
        /// Quem já tem uma foto deve usar CardSnapshot.StoredWeaponIndex
        /// dela, para não misturar estados.
        /// </summary>
        public static int StoredWeaponIndex => Current.StoredWeaponIndex;

        /// <summary>
        /// Slot do card onde a arma está: 0 principal, 1/2 secundárias,
        /// -1 guardada na mochila (ou índice inválido — que, como em
        /// <see cref="GetSecondary"/>, ainda autorrepara antes de
        /// responder, em vez de pular a verificação da invariante).
        /// </summary>
        public static int SlotOf(int weaponIndex) =>
            Current.SlotOf(weaponIndex);

        /// <summary>true se a arma está no card (principal ou secundária).</summary>
        public static bool IsInCard(int weaponIndex) => SlotOf(weaponIndex) >= 0;

        /// <summary>
        /// Tocar num slot do card pela numeração do card
        /// (<see cref="SlotPrincipal"/> 0, <see cref="SlotSecondary0"/> 1,
        /// <see cref="SlotSecondary1"/> 2): principal (re)arma com ela,
        /// secundária troca de lugar com a principal e (re)arma. É o
        /// toque unificado — preferir este a traduzir slot do card para
        /// índice de secundária na mão, onde passar SlotSecondary0 (1)
        /// para <see cref="SelectSecondary"/> selecionaria a OUTRA
        /// secundária (a pistola no padrão). Punho é
        /// <see cref="SelectFist"/>, fora dos slots. Slot inválido é
        /// ignorado como nas outras ações (com o autorreparo de sempre).
        /// </summary>
        public static void SelectCardSlot(int slot)
        {
            if (slot == SlotPrincipal) SelectPrincipal();
            else if (slot == SlotSecondary0) SelectSecondary(0);
            else if (slot == SlotSecondary1) SelectSecondary(1);
            else SelectSecondary(slot); // inválido: só autorreparo, sem toque
        }

        /// <summary>
        /// Tocar numa secundária pelo ÍNDICE dela (0/1 — não confundir
        /// com SlotSecondary0/1, que valem 1/2; para slot do card use
        /// <see cref="SelectCardSlot"/>): ela vira a principal, a antiga
        /// principal ocupa o lugar dela, e o personagem (re)arma com a
        /// nova principal.
        /// </summary>
        public static void SelectSecondary(int slot)
        {
            CardSnapshot before = CaptureRaw();
            RepairIfInconsistent();
            // Limite é o contrato (2 secundárias), não o tamanho do
            // array — que pré-reparo poderia estar corrompido. Slot
            // inválido não toca no estado, mas o reparo acima já curou
            // uma eventual corrupção (notifica só se a foto mudou).
            if (slot < 0 || slot > SlotSecondary1 - 1)
            {
                NotifyIfChanged(before);
                return;
            }
            int oldPrincipal = s_PrincipalIndex;
            s_PrincipalIndex = s_SecondaryIndices[slot];
            s_SecondaryIndices[slot] = oldPrincipal;
            s_IsArmed = true;
            NotifyIfChanged(before);
        }

        /// <summary>Tocar no punho: desarma (posições do card intactas).</summary>
        public static void SelectFist()
        {
            CardSnapshot before = CaptureRaw();
            RepairIfInconsistent();
            s_IsArmed = false;
            NotifyIfChanged(before);
        }

        /// <summary>Tocar na principal: (re)arma com ela.</summary>
        public static void SelectPrincipal()
        {
            CardSnapshot before = CaptureRaw();
            RepairIfInconsistent();
            s_IsArmed = true;
            NotifyIfChanged(before);
        }

        /// <summary>
        /// Equipar arma da mochila para um slot do card (0 principal,
        /// 1/2 secundárias); a arma deslocada vai para a mochila. Ver a
        /// semântica completa na doc da classe.
        /// </summary>
        public static void EquipFromBackpack(int weaponIndex, int targetSlot)
        {
            CardSnapshot before = CaptureRaw();
            RepairIfInconsistent();
            // Índice/slot inválido não toca no estado, mas o reparo
            // acima já curou uma eventual corrupção (notifica só se a
            // foto mudou), como em toda ação.
            if (weaponIndex < 0 || weaponIndex >= WeaponCount ||
                targetSlot < SlotPrincipal || targetSlot > SlotSecondary1)
            {
                NotifyIfChanged(before);
                return;
            }
            // Slot atual lido da foto já reparada: sem duplicada, cada
            // arma tem no máximo um slot — nunca ambíguo.
            int currentSlot = CaptureRaw().SlotOf(weaponIndex);
            if (currentSlot == targetSlot)
            {
                // Já está nesse slot: só (re)arma se for a principal e
                // estava de punho; nos demais casos é reafirmação pura,
                // sem evento (NotifyIfChanged compara e suprime).
                if (targetSlot == SlotPrincipal) s_IsArmed = true;
                NotifyIfChanged(before);
                return;
            }

            if (currentSlot == SlotPrincipal)
            {
                // Principal indo para um slot de secundária: troca com ela
                // e arma com a nova principal (nada vai para a mochila).
                int secondary = targetSlot - 1;
                s_PrincipalIndex = s_SecondaryIndices[secondary];
                s_SecondaryIndices[secondary] = weaponIndex;
                s_IsArmed = true;
            }
            else if (currentSlot > SlotPrincipal && targetSlot == SlotPrincipal)
            {
                // Secundária promovida a principal: troca de posições.
                int secondary = currentSlot - 1;
                s_SecondaryIndices[secondary] = s_PrincipalIndex;
                s_PrincipalIndex = weaponIndex;
                s_IsArmed = true;
            }
            else if (currentSlot > SlotPrincipal)
            {
                // Secundária trocando de slot com a outra secundária.
                int from = currentSlot - 1;
                int to = targetSlot - 1;
                int displaced = s_SecondaryIndices[to];
                s_SecondaryIndices[to] = weaponIndex;
                s_SecondaryIndices[from] = displaced;
            }
            else
            {
                // Guardada na mochila entrando no card: a deslocada sai do
                // card (volta a aparecer em StoredWeaponIndices).
                if (targetSlot == SlotPrincipal)
                {
                    s_PrincipalIndex = weaponIndex;
                    s_IsArmed = true;
                }
                else
                {
                    s_SecondaryIndices[targetSlot - 1] = weaponIndex;
                }
            }
            NotifyIfChanged(before);
        }

        /// <summary>
        /// Volta ao padrão (principal Rifle, secundárias Escopeta/Pistola,
        /// armado). Para nova sessão/captura; dispara <see cref="Changed"/>
        /// só se algo realmente mudou (já no padrão = sem evento).
        /// </summary>
        public static void ResetToDefault()
        {
            CardSnapshot before = CaptureRaw();
            s_PrincipalIndex = DefaultPrincipal;
            if (s_SecondaryIndices == null ||
                s_SecondaryIndices.Length != 2)
                s_SecondaryIndices = new int[2];
            s_SecondaryIndices[0] = DefaultSecondary0;
            s_SecondaryIndices[1] = DefaultSecondary1;
            s_IsArmed = true;
            NotifyIfChanged(before);
        }
    }
}
