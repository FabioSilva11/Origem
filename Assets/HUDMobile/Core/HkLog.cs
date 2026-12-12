#if !ORIGEM_HKLOG_OFF && !ORIGEM_HKLOG_VERBOSE
using System;
#endif
#if !ORIGEM_HKLOG_OFF
using System.Globalization;
using System.Text;
#else
using System.Runtime.CompilerServices;
#endif
using Blocks.Gameplay.Core;
using Unity.Netcode;
using UnityEngine;

namespace Origem.HudMobile
{
    // Enums do log: valores fechados, mapeados p/ snake_case por tabela
    // explícita no HkLog (nunca ToString().ToLower()).
    public enum HkView { Hit, Feed }
    public enum HkVia { Init, Enter, Count, Poll, Trailing }
    public enum HkSessionState { Init, Enter, Leave }
    public enum HkUnsubscribeReason { Despawned, BecameLocal, Dead, Leave, Destroy }
    public enum HkHitKind { Normal, Headshot, Kill }
    public enum HkInfer { RatioInWindow, RatioBelow, RatioAbove, NonHitscan, NoWeapon, Lethal, Error }
    public enum HkTickState { Played, Throttled, Searching, Missing, None }
    public enum HkTickDefState { Found, GaveUp, MissingField, Error }
    public enum HkReflectionState { FieldMissing, Error }
    public enum HkAggReason { Window, Leave, Destroy }
    public enum HkDecision { Post, Pending, IgnoreMenu, IgnoreDemo, IgnoreDup, IgnoreState, Respawn }
    public enum HkPendingReason { WaitingHealth, WaitingKiller, WaitingNames, None }
    public enum HkPendingOutcome { Resolved, Deadline, VictimDespawned, Replaced, ReplacedByPost, Leave, Destroy }
    public enum HkFeedKind { Kill, Self, Unknown }

    /// <summary>
    /// Log de debug do hitmarker + killfeed (C7/R11, plano em
    /// hud-mobile/HITMARKER-KILLFEED-LOG-PLANO.md). Uma linha por evento,
    /// formato único parseável por split + chave=valor:
    ///
    ///   [HKLOG] v=1 seq=&lt;n&gt; t=&lt;seg.mmm&gt; frame=&lt;n&gt; view=&lt;hit|feed&gt;
    ///           epoch=&lt;n&gt; role=&lt;host|client|na&gt; local=&lt;clientId|na&gt;
    ///           evt=&lt;evento&gt; chave=valor ...
    ///
    /// CHAVES (sem opção nova de interface, por desenho):
    ///   - Núcleo SEMPRE ligado, enxuto: é a única forma de o log existir
    ///     no APK Android lançado pelo ícone (argumento não é ligável num
    ///     aparelho comum). O jogador não vê logcat; volume limitado pelo
    ///     teto de hit normal + agregação (abaixo).
    ///   - Verbose (heartbeat/contadores) só com argumento -hudDebugLog
    ///     (player Linux/Editor) ou define ORIGEM_HKLOG_VERBOSE.
    ///   - Kill-switch de loja: define ORIGEM_HKLOG_OFF compila o núcleo
    ///     fora e VENCE o verbose: sem estado estático (nem o
    ///     StringBuilder), sem formatação, sem Debug.Log, e
    ///     <see cref="Enabled"/>/<see cref="Verbose"/> viram const false
    ///     (o compilador elimina os ramos atrás deles). A API recebe só
    ///     primitivos/enums — chamador nunca monta string — então o
    ///     resíduo no OFF é a chamada vazia (AggressiveInlining só no
    ///     OFF: corpo vazio some no chamador, zero alocação) + avaliar os
    ///     argumentos no chamador; valor que só existe p/ o log deve ficar atrás de
    ///     <see cref="Enabled"/>/<see cref="Verbose"/>. (Eliminar até a
    ///     chamada pediria [Conditional] com símbolo positivo definido
    ///     no projeto inteiro; um #define local não alcança o chamador.)
    ///
    /// REGRAS DO FORMATO: sem espaço dentro de valor; nome de jogador
    /// NUNCA entra (só clientIds — nome tem espaço/quebra e expõe dado em
    /// logcat); números em cultura invariante (ponto decimal mesmo em
    /// pt-BR); sentinela única "na"; booleanos 0|1; enums snake_case por
    /// mapa explícito (valor sem entrada no mapa = "na", nunca string
    /// crua). seq é monotônico por processo e atribuído SÓ na emissão:
    /// buraco = perda na coleta, nunca agregação (agregado se lê nos
    /// contadores do hit_agg). t = Time.unscaledTime (pausa não distorce).
    /// epoch é por view (0 no menu; BeginEnter incrementa ANTES da
    /// descoberta de entrada; session enter sai depois, com watched
    /// final; na saída, unsubscribes no epoch velho e session leave por
    /// último). role/local lidos do NetworkManager a cada linha.
    ///
    /// THROTTLE: teto de 20 linhas/s de hit kind=normal mostrado (janela
    /// fixa de 1 s; rajada de fronteira ~40 é aceitável e declarada).
    /// headshot/kill e o 1º suprimido do episódio (shown=0, prova do
    /// HK-14) furam o teto. Excedente, suprimidos seguintes e dano tiny
    /// (0 &lt; dano &lt;= 0,01 nosso) viram contadores e saem em 1
    /// hit_agg por janela (flush também em leave/destroy, com window_ms
    /// real). dmg_sum/dmg_max/last_victim do hit_agg são SÓ do agregado,
    /// p/ somar com as linhas emitidas e reconstruir o total.
    ///
    /// Log é observador: nenhum ramo de gameplay depende dele e nenhuma
    /// exceção vaza daqui (formatação dentro de try interno).
    /// </summary>
    public static class HkLog
    {
#if ORIGEM_HKLOG_OFF
        public const bool Enabled = false;
#else
        public const bool Enabled = true;
#endif

#if !ORIGEM_HKLOG_OFF && !ORIGEM_HKLOG_VERBOSE
        private static readonly bool s_VerboseArg = HasVerboseArgument();

        private static bool HasVerboseArgument()
        {
            try
            {
                foreach (string arg in Environment.GetCommandLineArgs())
                    if (arg == "-hudDebugLog") return true;
            }
            catch { /* sem argumentos legíveis: verbose desligado */ }
            return false;
        }
#endif

        /// <summary>
        /// Verbose (heartbeat): -hudDebugLog ou define; OFF vence. Nos
        /// modos por define é const (ramo do chamador some na compilação);
        /// só no modo por argumento é propriedade lida em runtime.
        /// </summary>
#if ORIGEM_HKLOG_OFF
        public const bool Verbose = false;
#elif ORIGEM_HKLOG_VERBOSE
        public const bool Verbose = true;
#else
        public static bool Verbose => s_VerboseArg;
#endif

#if !ORIGEM_HKLOG_OFF
        private const int NormalHitCapPerSecond = 20;

        private static long s_Seq;
        private static int s_EpochHit;
        private static int s_EpochFeed;
        private static readonly StringBuilder s_Sb = new StringBuilder(320);

        // Janela fixa de 1 s do teto/agregação de hit (view=hit).
        private static float s_WindowStart = -1f;
        private static int s_NormalLines;
        private static int s_AggSuppressed;
        private static int s_AggTiny;
        private static int s_AggOverflow;
        private static float s_AggDmgSum;
        private static float s_AggDmgMax;
        private static ulong s_AggLastVictim;
        private static bool s_AggHasLastVictim;
#endif // !ORIGEM_HKLOG_OFF (estado: nada alocado no modo OFF)

        // ------------------------------------------------------------------
        // Sessão / descoberta / assinatura (as duas views)
        // ------------------------------------------------------------------

        /// <summary>Entrada em partida: epoch novo ANTES da descoberta.</summary>
#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void BeginEnter(HkView view)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            if (view == HkView.Hit) s_EpochHit++;
            else if (view == HkView.Feed) s_EpochFeed++;
#endif
        }

#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void Session(HkView view, HkSessionState state, int watched)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            Begin(view, "session");
            Kv("state", SessionStateName(state));
            Kv("watched", watched);
            Emit();
#endif
        }

        /// <summary>
        /// Varredura de descoberta. spawned=-1 vira na; notReady=-1 omite o
        /// campo (só o Hitmarker tem not_ready). Quem chama decide quando
        /// logar (Init/entrada sempre; depois só com added/removed &gt; 0).
        /// </summary>
#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void Discover(HkView view, HkVia via, int spawned,
            int added, int removed, int watched, int notReady)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            Begin(view, "discover");
            Kv("via", ViaName(via));
            KvNa("spawned", spawned);
            Kv("added", added);
            Kv("removed", removed);
            Kv("watched", watched);
            if (notReady >= 0) Kv("not_ready", notReady);
            Emit();
#endif
        }

#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void SubscribeHit(HkVia via, ulong victim,
            float hp, bool hasHp, bool spawned)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            Begin(HkView.Hit, "subscribe");
            Kv("via", ViaName(via));
            Kv("victim", victim);
            KvHp("hp", hp, hasHp);
            KvBool("spawned", spawned);
            Emit();
#endif
        }

#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void SubscribeFeed(HkVia via, ulong victim,
            PlayerLifeState baseline, bool hasBaseline, bool spawned)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            Begin(HkView.Feed, "subscribe");
            Kv("via", ViaName(via));
            Kv("victim", victim);
            Kv("baseline", hasBaseline ? LifeStateName(baseline) : "na");
            KvBool("spawned", spawned);
            Emit();
#endif
        }

#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void Unsubscribe(HkView view, ulong victim,
            bool hasVictim, HkUnsubscribeReason reason)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            Begin(view, "unsubscribe");
            KvId("victim", victim, hasVictim);
            Kv("reason", UnsubscribeReasonName(reason));
            Emit();
#endif
        }

        /// <summary>
        /// 1× por processo/view é responsabilidade de quem chama. É a
        /// única API com string, e ela NUNCA sai crua: só os nomes de
        /// campo da lista explícita abaixo entram na linha; qualquer
        /// outro valor (inclusive nome de jogador passado por engano)
        /// vira "na". Campo novo = entrada nova aqui.
        /// </summary>
#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void Reflection(HkView view, HkReflectionState state, string field)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            Begin(view, "reflection");
            Kv("state", state == HkReflectionState.FieldMissing ? "field_missing"
                : state == HkReflectionState.Error ? "error" : "na");
            Kv("field", field == "m_RuntimeStats" ? "m_RuntimeStats"
                : field == "soundDefTargetHit" ? "soundDefTargetHit" : "na");
            Emit();
#endif
        }

#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void TickDef(HkTickDefState state, int attempts)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            Begin(HkView.Hit, "tick_def");
            Kv("state", state == HkTickDefState.Found ? "found"
                : state == HkTickDefState.GaveUp ? "gave_up"
                : state == HkTickDefState.MissingField ? "missing_field"
                : state == HkTickDefState.Error ? "error" : "na");
            Kv("attempts", attempts);
            Emit();
#endif
        }

        // ------------------------------------------------------------------
        // Hitmarker: acerto + agregação com teto
        // ------------------------------------------------------------------

#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void Hit(HkHitKind kind, ulong victim, float dmg,
            float hpBefore, float hpAfter, ulong source,
            ModificationSource sourceType, float baseDmg, bool hasBase,
            float ratio, bool hasRatio, bool hitscan, HkInfer infer,
            bool shown, HkTickState tick)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            try
            {
                EnsureWindow();
                if (shown && kind == HkHitKind.Normal)
                {
                    if (s_NormalLines >= NormalHitCapPerSecond)
                    {
                        s_AggOverflow++;
                        NoteAggregated(dmg, victim);
                        return;
                    }
                    s_NormalLines++;
                }
                Begin(HkView.Hit, "hit");
                Kv("kind", kind == HkHitKind.Kill ? "kill"
                    : kind == HkHitKind.Headshot ? "headshot"
                    : kind == HkHitKind.Normal ? "normal" : "na");
                Kv("color", kind == HkHitKind.Kill ? "red"
                    : kind == HkHitKind.Headshot ? "yellow"
                    : kind == HkHitKind.Normal ? "white" : "na");
                Kv("victim", victim);
                KvF2("dmg", dmg);
                KvF1("hp_before", hpBefore);
                KvF1("hp_after", hpAfter);
                Kv("source", source);
                Kv("source_type", SourceTypeName(sourceType));
                if (hasBase) KvF2("base", baseDmg); else Kv("base", "na");
                if (hasRatio) KvF2("ratio", ratio); else Kv("ratio", "na");
                KvBool("hitscan", hitscan);
                Kv("infer", InferName(infer));
                KvBool("shown", shown);
                Kv("tick", TickStateName(tick));
                Emit();
            }
            catch { /* log nunca derruba o handler de dano */ }
#endif
        }

        /// <summary>Acerto nosso com 0 &lt; dano &lt;= 0,01: só contador.</summary>
#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void NoteTiny(float dmg, ulong victim)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            try { EnsureWindow(); s_AggTiny++; NoteAggregated(dmg, victim); }
            catch { }
#endif
        }

        /// <summary>Suprimido além do 1º do episódio: só contador.</summary>
#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void NoteSuppressed(float dmg, ulong victim)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            try { EnsureWindow(); s_AggSuppressed++; NoteAggregated(dmg, victim); }
            catch { }
#endif
        }

        /// <summary>
        /// Fecha a janela de 1 s se ela venceu (1 comparação; chamar do
        /// Update em partida). Sem contador, só gira a janela em silêncio.
        /// </summary>
#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void TickHitWindow()
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            try
            {
                if (s_WindowStart >= 0f
                    && Time.unscaledTime >= s_WindowStart + 1f)
                    EnsureWindow();
            }
            catch { }
#endif
        }

        /// <summary>Flush do hit_agg em leave/destroy (window_ms real).</summary>
#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void FlushHitAgg(HkAggReason reason)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            try
            {
                EmitAgg(reason);
                s_WindowStart = -1f;
                s_NormalLines = 0;
            }
            catch { }
#endif
        }

#if !ORIGEM_HKLOG_OFF
        private static void EnsureWindow()
        {
            float now = Time.unscaledTime;
            if (s_WindowStart < 0f)
            {
                s_WindowStart = Mathf.Floor(now);
                s_NormalLines = 0;
                return;
            }
            if (now >= s_WindowStart + 1f)
            {
                EmitAgg(HkAggReason.Window);
                s_WindowStart = Mathf.Floor(now);
                s_NormalLines = 0;
            }
        }

        private static void NoteAggregated(float dmg, ulong victim)
        {
            s_AggDmgSum += dmg;
            if (dmg > s_AggDmgMax) s_AggDmgMax = dmg;
            s_AggLastVictim = victim;
            s_AggHasLastVictim = true;
        }

        private static void EmitAgg(HkAggReason reason)
        {
            int total = s_AggSuppressed + s_AggTiny + s_AggOverflow;
            if (total <= 0) return;
            float windowMs = s_WindowStart >= 0f
                ? Mathf.Max(0f, (Time.unscaledTime - s_WindowStart) * 1000f)
                : 0f;
            Begin(HkView.Hit, "hit_agg");
            Kv("window_ms", (int)(windowMs + 0.5f));
            Kv("reason", reason == HkAggReason.Window ? "window"
                : reason == HkAggReason.Leave ? "leave"
                : reason == HkAggReason.Destroy ? "destroy" : "na");
            Kv("suppressed", s_AggSuppressed);
            Kv("tiny", s_AggTiny);
            Kv("overflow", s_AggOverflow);
            KvF2("dmg_sum", s_AggDmgSum);
            KvF2("dmg_max", s_AggDmgMax);
            KvId("last_victim", s_AggLastVictim, s_AggHasLastVictim);
            Emit();
            s_AggSuppressed = 0;
            s_AggTiny = 0;
            s_AggOverflow = 0;
            s_AggDmgSum = 0f;
            s_AggDmgMax = 0f;
            s_AggHasLastVictim = false;
        }
#endif // !ORIGEM_HKLOG_OFF

        // ------------------------------------------------------------------
        // KillFeed (API pronta p/ o commit 2; sem uso neste commit)
        // ------------------------------------------------------------------

#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void Transition(ulong victim,
            PlayerLifeState prev, bool hasPrev,
            PlayerLifeState next, bool hasNext,
            float hp, bool hasHp, ulong source, bool hasSource,
            ModificationSource sourceType, bool hasSourceType,
            HkDecision decision)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            Begin(HkView.Feed, "transition");
            Kv("victim", victim);
            Kv("prev", hasPrev ? LifeStateName(prev) : "na");
            Kv("new", hasNext ? LifeStateName(next) : "na");
            KvHp("hp", hp, hasHp);
            KvId("source", source, hasSource);
            Kv("source_type", hasSourceType ? SourceTypeName(sourceType) : "na");
            Kv("decision", DecisionName(decision));
            Emit();
#endif
        }

#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void PendingStart(ulong victim, HkPendingReason reason,
            float hp, bool hasHp, ulong source, bool hasSource,
            ModificationSource sourceType, bool hasSourceType)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            Begin(HkView.Feed, "pending_start");
            Kv("victim", victim);
            Kv("reason", PendingReasonName(reason));
            KvHp("hp", hp, hasHp);
            KvId("source", source, hasSource);
            Kv("source_type", hasSourceType ? SourceTypeName(sourceType) : "na");
            Emit();
#endif
        }

#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void PendingSourceChange(ulong victim,
            ulong sourceBefore, bool hasSourceBefore,
            ulong sourceAfter, bool hasSourceAfter,
            float hpBefore, bool hasHpBefore,
            float hpAfter, bool hasHpAfter, int waitedMs)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            Begin(HkView.Feed, "pending_source_change");
            Kv("victim", victim);
            KvId("source_before", sourceBefore, hasSourceBefore);
            KvId("source_after", sourceAfter, hasSourceAfter);
            KvHp("hp_before", hpBefore, hasHpBefore);
            KvHp("hp_after", hpAfter, hasHpAfter);
            Kv("waited_ms", waitedMs);
            Emit();
#endif
        }

#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void PendingEnd(ulong victim, HkPendingOutcome outcome,
            int waitMs, HkPendingReason reason)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            Begin(HkView.Feed, "pending_end");
            Kv("victim", victim);
            Kv("outcome", PendingOutcomeName(outcome));
            Kv("wait_ms", waitMs);
            Kv("reason", PendingReasonName(reason));
            Emit();
#endif
        }

#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void FeedPost(HkFeedKind kind, ulong killer, bool hasKiller,
            ulong victim, float hp, bool hasHp,
            ModificationSource sourceType, bool hasSourceType,
            int waitMs, int entries)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            Begin(HkView.Feed, "feed_post");
            Kv("kind", kind == HkFeedKind.Kill ? "kill"
                : kind == HkFeedKind.Self ? "self"
                : kind == HkFeedKind.Unknown ? "unknown" : "na");
            KvId("killer", killer, hasKiller);
            Kv("victim", victim);
            KvHp("hp", hp, hasHp);
            Kv("source_type", hasSourceType ? SourceTypeName(sourceType) : "na");
            Kv("wait_ms", waitMs);
            Kv("entries", entries);
            Emit();
#endif
        }

#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void Demo(int entries, int pinned)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
            Begin(HkView.Feed, "demo");
            Kv("state", "on");
            Kv("entries", entries);
            Kv("pinned", pinned);
            Emit();
#endif
        }

        // ------------------------------------------------------------------
        // Verbose (só -hudDebugLog / define; nunca no núcleo)
        // ------------------------------------------------------------------

        /// <summary>
        /// Heartbeat de 10 s em partida. -1 vira na (campo que a view não
        /// tem: entries é do feed, filtered_* são do hitmarker).
        /// </summary>
#if ORIGEM_HKLOG_OFF
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        public static void Heartbeat(HkView view, int watched, int handlers,
            int pending, int entries, int spawned,
            int filteredOther, int filteredType)
        {
#if ORIGEM_HKLOG_OFF
            return;
#else
#if !ORIGEM_HKLOG_VERBOSE
            if (!Verbose) return; // no define, Verbose é const true (CS0162)
#endif
            Begin(view, "heartbeat");
            Kv("watched", watched);
            Kv("handlers", handlers);
            KvNa("pending", pending);
            KvNa("entries", entries);
            KvNa("spawned", spawned);
            KvNa("filtered_other", filteredOther);
            KvNa("filtered_type", filteredType);
            Emit();
#endif
        }

        // ------------------------------------------------------------------
        // Formatação (cultura invariante, sem boxing, StringBuilder único)
        // ------------------------------------------------------------------

#if !ORIGEM_HKLOG_OFF
        private static long s_PendingSeq;

        private static void Begin(HkView view, string evt)
        {
            s_Sb.Length = 0;
            s_PendingSeq = s_Seq + 1;
            s_Sb.Append("[HKLOG] v=1 seq=");
            s_Sb.Append(s_PendingSeq);
            s_Sb.Append(" t=");
            s_Sb.Append(Time.unscaledTime.ToString("0.000", CultureInfo.InvariantCulture));
            s_Sb.Append(" frame=");
            s_Sb.Append(Time.frameCount);
            if (view == HkView.Hit) { s_Sb.Append(" view=hit epoch="); s_Sb.Append(s_EpochHit); }
            else if (view == HkView.Feed) { s_Sb.Append(" view=feed epoch="); s_Sb.Append(s_EpochFeed); }
            else s_Sb.Append(" view=na epoch=na");
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening)
            {
                s_Sb.Append(" role=na local=na");
            }
            else
            {
                s_Sb.Append(nm.IsHost ? " role=host local=" : " role=client local=");
                s_Sb.Append(nm.LocalClientId);
            }
            s_Sb.Append(" evt=");
            s_Sb.Append(evt);
        }

        private static void Emit()
        {
            try
            {
                string line = s_Sb.ToString();
                s_Seq = s_PendingSeq; // seq só é consumido na emissão
                Debug.Log(line);
            }
            catch { /* log é observador: nunca derruba quem chamou */ }
        }

        private static void Kv(string key, string value)
        {
            s_Sb.Append(' '); s_Sb.Append(key); s_Sb.Append('='); s_Sb.Append(value);
        }

        private static void Kv(string key, int value)
        {
            s_Sb.Append(' '); s_Sb.Append(key); s_Sb.Append('='); s_Sb.Append(value);
        }

        private static void Kv(string key, ulong value)
        {
            s_Sb.Append(' '); s_Sb.Append(key); s_Sb.Append('='); s_Sb.Append(value);
        }

        private static void KvNa(string key, int value)
        {
            if (value < 0) Kv(key, "na"); else Kv(key, value);
        }

        private static void KvId(string key, ulong value, bool has)
        {
            if (has) Kv(key, value); else Kv(key, "na");
        }

        private static void KvBool(string key, bool value) => Kv(key, value ? 1 : 0);

        private static void KvF1(string key, float value)
            => Kv(key, value.ToString("0.0", CultureInfo.InvariantCulture));

        private static void KvF2(string key, float value)
            => Kv(key, value.ToString("0.00", CultureInfo.InvariantCulture));

        private static void KvHp(string key, float hp, bool hasHp)
        {
            if (hasHp) KvF1(key, hp); else Kv(key, "na");
        }

        // Mapas explícitos p/ snake_case (valor novo sem entrada = "na").
        private static string ViaName(HkVia via)
            => via == HkVia.Init ? "init" : via == HkVia.Enter ? "enter"
             : via == HkVia.Count ? "count" : via == HkVia.Poll ? "poll"
             : via == HkVia.Trailing ? "trailing" : "na";

        private static string SessionStateName(HkSessionState state)
            => state == HkSessionState.Init ? "init"
             : state == HkSessionState.Enter ? "enter"
             : state == HkSessionState.Leave ? "leave" : "na";

        private static string UnsubscribeReasonName(HkUnsubscribeReason reason)
            => reason == HkUnsubscribeReason.Despawned ? "despawned"
             : reason == HkUnsubscribeReason.BecameLocal ? "became_local"
             : reason == HkUnsubscribeReason.Dead ? "dead"
             : reason == HkUnsubscribeReason.Leave ? "leave"
             : reason == HkUnsubscribeReason.Destroy ? "destroy" : "na";

        private static string InferName(HkInfer infer)
            => infer == HkInfer.RatioInWindow ? "ratio_in_window"
             : infer == HkInfer.RatioBelow ? "ratio_below"
             : infer == HkInfer.RatioAbove ? "ratio_above"
             : infer == HkInfer.NonHitscan ? "non_hitscan"
             : infer == HkInfer.NoWeapon ? "no_weapon"
             : infer == HkInfer.Lethal ? "lethal"
             : infer == HkInfer.Error ? "error" : "na";

        private static string TickStateName(HkTickState tick)
            => tick == HkTickState.Played ? "played"
             : tick == HkTickState.Throttled ? "throttled"
             : tick == HkTickState.Searching ? "searching"
             : tick == HkTickState.Missing ? "missing"
             : tick == HkTickState.None ? "none" : "na";

        private static string DecisionName(HkDecision decision)
            => decision == HkDecision.Post ? "post"
             : decision == HkDecision.Pending ? "pending"
             : decision == HkDecision.IgnoreMenu ? "ignore_menu"
             : decision == HkDecision.IgnoreDemo ? "ignore_demo"
             : decision == HkDecision.IgnoreDup ? "ignore_dup"
             : decision == HkDecision.IgnoreState ? "ignore_state"
             : decision == HkDecision.Respawn ? "respawn" : "na";

        private static string PendingReasonName(HkPendingReason reason)
            => reason == HkPendingReason.WaitingHealth ? "waiting_health"
             : reason == HkPendingReason.WaitingKiller ? "waiting_killer"
             : reason == HkPendingReason.WaitingNames ? "waiting_names"
             : reason == HkPendingReason.None ? "none" : "na";

        private static string PendingOutcomeName(HkPendingOutcome outcome)
            => outcome == HkPendingOutcome.Resolved ? "resolved"
             : outcome == HkPendingOutcome.Deadline ? "deadline"
             : outcome == HkPendingOutcome.VictimDespawned ? "victim_despawned"
             : outcome == HkPendingOutcome.Replaced ? "replaced"
             : outcome == HkPendingOutcome.ReplacedByPost ? "replaced_by_post"
             : outcome == HkPendingOutcome.Leave ? "leave"
             : outcome == HkPendingOutcome.Destroy ? "destroy" : "na";

        private static string LifeStateName(PlayerLifeState state)
            => state == PlayerLifeState.InitialSpawn ? "initial_spawn"
             : state == PlayerLifeState.Eliminated ? "eliminated"
             : state == PlayerLifeState.Respawned ? "respawned" : "na";

        private static string SourceTypeName(ModificationSource sourceType)
            => sourceType == ModificationSource.Unknown ? "unknown"
             : sourceType == ModificationSource.Regeneration ? "regeneration"
             : sourceType == ModificationSource.Damage ? "damage"
             : sourceType == ModificationSource.Healing ? "healing"
             : sourceType == ModificationSource.Consumption ? "consumption"
             : sourceType == ModificationSource.Environmental ? "environmental"
             : sourceType == ModificationSource.Direct ? "direct" : "na";
#endif // !ORIGEM_HKLOG_OFF (formatação/mapas fora do assembly no OFF)
    }
}
