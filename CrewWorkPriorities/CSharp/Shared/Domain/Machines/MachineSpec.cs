// contract 2.22.0 (base commit); 2.22.4 C0 (SPEC-2.22.4 §3.1, §4.1): state kinds, dwell, preemption and explicit ignores
// are frozen surface. Owner after fan-out: K2 (Validate rules 1-8 of §3.1; C0 keeps the 2.22.0 checks, read through the
// kinds, so every existing spec validates as before). Pure: BCL only, no game type, no clock; the instance is immutable once
// built (R13 checks static state only; a spec is kept in a static readonly field of its feature).
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What kind of state a row is (2.22.4 §3.1): every state of every machine has exactly one. Timed leaves by itself;
    /// Watched has an I2 horizon but does not move; Held lasts as long as an outside holder (a player's order, being down,
    /// docked); Ground is where timeouts lead (at most one per machine); Terminal ends a run.
    /// </summary>
    internal enum StateKind : byte
    {
        /// <summary>A finite timeout that moves the run to its target state.</summary>
        Timed = 0,
        /// <summary>A finite horizon: overdue is reported by MachineWatch (I2), the state does not change.</summary>
        Watched = 1,
        /// <summary>No timeout: a named holder outside CWP keeps it (D10: exempt from the timeout rule).</summary>
        Held = 2,
        /// <summary>No timeout: "nothing going on", where timeouts lead (D10: exempt; was Resting).</summary>
        Ground = 3,
        /// <summary>The end of a run: no timeout, no transition out.</summary>
        Terminal = 4,
    }

    /// <summary>
    /// A state machine as data (2.22 design §3.3): every state has a row (its words, its kind, its timeout and where a timeout
    /// goes, its dwell), and the transitions are a table of (state, event) → state. Built once with <see cref="Define"/>, then
    /// read only. <see cref="Validate"/> is asked at load, by cwp_board check and by the static machine checker
    /// (MachineCatalog, tools/replay machines): a state left without a way out is invariant I2's "stuck half-way" written
    /// into the code.
    /// </summary>
    internal sealed class MachineSpec<S, E> where S : struct, Enum where E : struct, Enum
    {
        /// <summary>One state's row.</summary>
        internal readonly struct StateRow
        {
            /// <summary>Seconds a run may stay in it (Timed: then it moves; Watched: the I2 horizon); +infinity otherwise.</summary>
            public readonly float Timeout;
            /// <summary>Where a run goes when a Timed state's timeout passes (the state itself for the other kinds).</summary>
            public readonly S OnTimeout;
            /// <summary>Nothing follows it (no outgoing transition, no timeout).</summary>
            public readonly bool Terminal;
            /// <summary>Its name in Traditional Chinese, for the journal and cwp_board why ("退下").</summary>
            public readonly string Zh;
            /// <summary>2.22.4: the state's kind (§3.1).</summary>
            public readonly StateKind Kind;
            /// <summary>2.22.4: seconds a run stays at least before a non-preempting event may move it (0: none).</summary>
            public readonly float Dwell;
            /// <summary>2.22.4: who holds a Held state ("玩家命令"); empty for the other kinds.</summary>
            public readonly string Holder;

            /// <summary>Builds a row (2.22.0 form: the kind follows from terminal and resting; no dwell, no holder).</summary>
            public StateRow(float timeout, S onTimeout, bool terminal, bool resting, string zh)
                : this(terminal ? StateKind.Terminal : resting ? StateKind.Ground : StateKind.Timed, timeout, onTimeout, zh, 0f, "")
            {
            }

            /// <summary>Builds a row of <paramref name="kind"/> (2.22.4).</summary>
            public StateRow(StateKind kind, float timeout, S onTimeout, string zh, float dwell, string holder)
            {
                Kind = kind;
                Timeout = timeout;
                OnTimeout = onTimeout;
                Terminal = kind == StateKind.Terminal;
                Zh = zh ?? "";
                Dwell = dwell;
                Holder = holder ?? "";
            }

            /// <summary>The same row with a dwell of <paramref name="seconds"/>.</summary>
            public StateRow WithDwell(float seconds) => new StateRow(Kind, Timeout, OnTimeout, Zh, seconds, Holder);

            /// <summary>The state leaves by itself after its timeout (2.22.4: its kind is Timed; same meaning as before).</summary>
            public bool Timed => Kind == StateKind.Timed;

            /// <summary>A state a run may rest in without a timeout (2.22.4: the Ground kind; kept for old callers).</summary>
            public bool Resting => Kind == StateKind.Ground;

            /// <summary>2.22.4: the state has an I2 horizon (Timed or Watched): MachineWatch reports a run past it.</summary>
            public bool HasHorizon => Kind == StateKind.Timed || Kind == StateKind.Watched;
        }

        /// <summary>Builds a spec: a row per state, then the transitions, then <see cref="Build"/>.</summary>
        internal sealed class Builder
        {
            /// <summary>The spec's name.</summary>
            private readonly string name;
            /// <summary>The start state.</summary>
            private readonly S start;
            /// <summary>The rows so far.</summary>
            private readonly Dictionary<S, StateRow> rows = new Dictionary<S, StateRow>();
            /// <summary>The transitions so far.</summary>
            private readonly Dictionary<(S, E), S> on = new Dictionary<(S, E), S>();
            /// <summary>2.22.4: dwells given before their state's row (applied at <see cref="Build"/>).</summary>
            private readonly Dictionary<S, float> dwells = new Dictionary<S, float>();
            /// <summary>2.22.4: the events that bypass a dwell.</summary>
            private readonly HashSet<E> preempts = new HashSet<E>();
            /// <summary>2.22.4: events ignored in every state, with the reason.</summary>
            private readonly Dictionary<E, string> ignoreAll = new Dictionary<E, string>();
            /// <summary>2.22.4: (state, event) pairs ignored, with the reason.</summary>
            private readonly Dictionary<(S, E), string> ignorePairs = new Dictionary<(S, E), string>();
            /// <summary>2.22.4: (state, event) pairs given twice with On (rule 8 reports them).</summary>
            private readonly List<(S, E)> doubled = new List<(S, E)>();

            /// <summary>Starts a spec named <paramref name="specName"/> whose runs begin in <paramref name="startState"/>.</summary>
            internal Builder(string specName, S startState)
            {
                name = specName ?? "";
                start = startState;
            }

            /// <summary>A timed state: after <paramref name="timeout"/> seconds in it a run goes to <paramref name="onTimeout"/>.</summary>
            public Builder State(S state, string zh, float timeout, S onTimeout) => Row(state, new StateRow(StateKind.Timed, timeout, onTimeout, zh, 0f, ""));

            /// <summary>A resting state: no timeout, but it has transitions out (2.22.4: an alias of <see cref="Ground"/>).</summary>
            public Builder Resting(S state, string zh) => Ground(state, zh);

            /// <summary>2.22.4: the Ground state (at most one per machine): no timeout, where timeouts lead.</summary>
            public Builder Ground(S state, string zh) => Row(state, new StateRow(StateKind.Ground, float.PositiveInfinity, state, zh, 0f, ""));

            /// <summary>2.22.4: a Watched state: past <paramref name="horizon"/> seconds the I2 monitor reports the run; it does not move.</summary>
            public Builder Watched(S state, string zh, float horizon) => Row(state, new StateRow(StateKind.Watched, horizon, state, zh, 0f, ""));

            /// <summary>2.22.4: a Held state: no timeout while <paramref name="holder"/> (outside CWP) holds it.</summary>
            public Builder Held(S state, string zh, string holder) => Row(state, new StateRow(StateKind.Held, float.PositiveInfinity, state, zh, 0f, holder));

            /// <summary>A terminal state: no timeout, no transition out.</summary>
            public Builder Terminal(S state, string zh) => Row(state, new StateRow(StateKind.Terminal, float.PositiveInfinity, state, zh, 0f, ""));

            /// <summary>2.22.4: a run stays in <paramref name="state"/> at least <paramref name="seconds"/> before a non-preempting event moves it.</summary>
            public Builder Dwell(S state, float seconds)
            {
                dwells[state] = seconds;
                if (rows.TryGetValue(state, out var row)) { rows[state] = row.WithDwell(seconds); }
                return this;
            }

            /// <summary>2.22.4: <paramref name="ev"/> bypasses every dwell (a player's order, a reflex, going down).</summary>
            public Builder Preempts(E ev)
            {
                preempts.Add(ev);
                return this;
            }

            /// <summary>2.22.4: <paramref name="ev"/> is ignored in every state where it has no transition, for <paramref name="why"/>.</summary>
            public Builder Ignore(E ev, string why)
            {
                ignoreAll[ev] = why ?? "";
                return this;
            }

            /// <summary>2.22.4: <paramref name="ev"/> is ignored in <paramref name="state"/>, for <paramref name="why"/>.</summary>
            public Builder Ignore(S state, E ev, string why)
            {
                ignorePairs[(state, ev)] = why ?? "";
                return this;
            }

            /// <summary>Event <paramref name="ev"/> in <paramref name="from"/> leads to <paramref name="to"/> (a second row for the pair is recorded for rule 8).</summary>
            public Builder On(S from, E ev, S to)
            {
                if (on.ContainsKey((from, ev))) { doubled.Add((from, ev)); }
                on[(from, ev)] = to;
                return this;
            }

            /// <summary>The finished, read-only spec (not yet validated: ask <see cref="Validate"/>).</summary>
            public MachineSpec<S, E> Build()
            {
                foreach (var d in dwells)
                {
                    if (rows.TryGetValue(d.Key, out var row)) { rows[d.Key] = row.WithDwell(d.Value); }
                }
                return new MachineSpec<S, E>(name, start, rows, on, preempts, ignoreAll, ignorePairs, doubled);
            }

            /// <summary>Sets a state's row, keeping a dwell given before it.</summary>
            private Builder Row(S state, StateRow row)
            {
                rows[state] = dwells.TryGetValue(state, out float d) ? row.WithDwell(d) : row;
                return this;
            }
        }

        /// <summary>The spec's name ("傷兵").</summary>
        public readonly string Name;
        /// <summary>The state every run begins in.</summary>
        public readonly S Start;
        /// <summary>The rows, by state.</summary>
        private readonly Dictionary<S, StateRow> rows;
        /// <summary>The transitions.</summary>
        private readonly Dictionary<(S, E), S> on;
        /// <summary>2.22.4: the preempting events.</summary>
        private readonly HashSet<E> preempts;
        /// <summary>2.22.4: events ignored in every state.</summary>
        private readonly Dictionary<E, string> ignoreAll;
        /// <summary>2.22.4: ignored (state, event) pairs.</summary>
        private readonly Dictionary<(S, E), string> ignorePairs;
        /// <summary>2.22.4: pairs given twice (rule 8).</summary>
        private readonly List<(S, E)> doubled;

        /// <summary>Copies the builder's tables (the builder can't change a built spec).</summary>
        private MachineSpec(string name, S start, Dictionary<S, StateRow> rows, Dictionary<(S, E), S> on, HashSet<E> preempts,
            Dictionary<E, string> ignoreAll, Dictionary<(S, E), string> ignorePairs, List<(S, E)> doubled)
        {
            Name = name;
            Start = start;
            this.rows = new Dictionary<S, StateRow>(rows);
            this.on = new Dictionary<(S, E), S>(on);
            this.preempts = new HashSet<E>(preempts);
            this.ignoreAll = new Dictionary<E, string>(ignoreAll);
            this.ignorePairs = new Dictionary<(S, E), string>(ignorePairs);
            this.doubled = new List<(S, E)>(doubled);
        }

        /// <summary>Begins a spec named <paramref name="name"/> starting in <paramref name="start"/>.</summary>
        public static Builder Define(string name, S start) => new Builder(name, start);

        /// <summary>The row of a state (false: the state has none, which <see cref="Validate"/> reports).</summary>
        public bool TryRow(S state, out StateRow row) => rows.TryGetValue(state, out row);

        /// <summary>Where event <paramref name="ev"/> leads from <paramref name="from"/> (false: it doesn't apply there).</summary>
        public bool TryNext(S from, E ev, out S to) => on.TryGetValue((from, ev), out to);

        /// <summary>A state's Traditional Chinese name (its enum name when it has no row).</summary>
        public string Words(S state) => rows.TryGetValue(state, out var row) && row.Zh.Length > 0 ? row.Zh : state.ToString();

        /// <summary>2.22.4: the state's dwell in seconds (0: none, or no row).</summary>
        public float DwellOf(S state) => rows.TryGetValue(state, out var row) ? row.Dwell : 0f;

        /// <summary>2.22.4: the event bypasses every dwell.</summary>
        public bool IsPreempting(E ev) => preempts.Contains(ev);

        /// <summary>2.22.4: the (state, event) pair is covered by an Ignore (per event or per pair).</summary>
        public bool IsIgnored(S state, E ev) => ignoreAll.ContainsKey(ev) || ignorePairs.ContainsKey((state, ev));

        /// <summary>2.22.4: every value of S (distinct, in enum order).</summary>
        public IEnumerable<S> States => ((S[])Enum.GetValues(typeof(S))).Distinct();

        /// <summary>2.22.4: every transition of the table.</summary>
        public IEnumerable<(S From, E Ev, S To)> Edges => on.Select(p => (p.Key.Item1, p.Key.Item2, p.Value));

        /// <summary>2.22.4: how many Ignore entries the spec has (per event and per pair), for the checker's line.</summary>
        public int IgnoreCount => ignoreAll.Count + ignorePairs.Count;

        /// <summary>2.22.4: the (state, event) pairs given twice with On (rule 8; the later row won).</summary>
        public IReadOnlyList<(S State, E Ev)> Doubled => doubled;

        /// <summary>
        /// Checks the spec (2.22.0 rules read through the 2.22.4 kinds; K2 extends this to rules 1-8 of SPEC-2.22.4 §3.1):
        /// every value of S has a row; a Timed state's timeout is finite and positive and goes to a state with a row; a
        /// Watched state's horizon is finite and positive; a Held state names its holder; a terminal state has no transition
        /// out; every state is reachable from the start; from every state that isn't Terminal or Ground a Terminal or Ground
        /// state can be reached. Null when it holds, else one Traditional Chinese line naming the first problem.
        /// </summary>
        public string Validate()
        {
            var all = States.ToList();
            foreach (var s in all)
            {
                if (!rows.TryGetValue(s, out var row)) { return $"狀態機「{Name}」：狀態 {s} 沒有列"; }
                if (row.Kind == StateKind.Terminal || row.Kind == StateKind.Ground) { continue; }
                if (row.Kind == StateKind.Held)
                {
                    if (row.Holder.Length == 0) { return $"狀態機「{Name}」：{Words(s)} 是等候狀態，卻沒寫誰撐著它"; }
                    continue;
                }
                if (float.IsInfinity(row.Timeout) || float.IsNaN(row.Timeout) || row.Timeout <= 0f) { return $"狀態機「{Name}」：{Words(s)} 沒有有限的逾時"; }
                if (row.Kind == StateKind.Timed && !rows.ContainsKey(row.OnTimeout)) { return $"狀態機「{Name}」：{Words(s)} 逾時後去的 {row.OnTimeout} 沒有列"; }
            }
            foreach (var pair in on)
            {
                if (rows.TryGetValue(pair.Key.Item1, out var row) && row.Terminal) { return $"狀態機「{Name}」：終止狀態 {Words(pair.Key.Item1)} 還有出去的轉移（{pair.Key.Item2}）"; }
            }
            var reached = Reach(new[] { Start }, forward: true);
            var unreached = all.Where(s => !reached.Contains(s)).ToList();
            if (unreached.Count > 0) { return $"狀態機「{Name}」：從 {Words(Start)} 走不到 {Words(unreached[0])}"; }
            var settled = Reach(all.Where(s => rows[s].Terminal || rows[s].Resting), forward: false);
            var trapped = all.Where(s => !settled.Contains(s)).ToList();
            if (trapped.Count > 0) { return $"狀態機「{Name}」：{Words(trapped[0])} 走不到任何終止或可停留的狀態"; }
            return null;
        }

        /// <summary>The states reachable from <paramref name="from"/> (forward) or that can reach it (backward), by transitions and timeouts.</summary>
        private HashSet<S> Reach(IEnumerable<S> from, bool forward)
        {
            var edges = new List<(S From, S To)>();
            foreach (var pair in on) { edges.Add((pair.Key.Item1, pair.Value)); }
            foreach (var pair in rows)
            {
                if (pair.Value.Timed) { edges.Add((pair.Key, pair.Value.OnTimeout)); }
            }
            var seen = new HashSet<S>(from);
            var queue = new Queue<S>(seen);
            while (queue.Count > 0)
            {
                var s = queue.Dequeue();
                foreach (var e in edges)
                {
                    var (a, b) = forward ? (e.From, e.To) : (e.To, e.From);
                    if (EqualityComparer<S>.Default.Equals(a, s) && seen.Add(b)) { queue.Enqueue(b); }
                }
            }
            return seen;
        }
    }
}
