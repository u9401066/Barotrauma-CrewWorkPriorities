// contract 2.22.0 (base commit). Owner after fan-out: P4 behaviour (its first user, the casualty machine). Pure: BCL only,
// no game type, no clock; the instance is immutable once built (R13 checks static state only; a spec is kept in a static
// readonly field of its feature).
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A state machine as data (2.22 design §3.3): every state has a row (its words, its timeout and where a timeout goes),
    /// and the transitions are a table of (state, event) → state. Built once with <see cref="Define"/>, then read only.
    /// <see cref="Validate"/> is asked at load and by cwp_board check: a state left without a way out is invariant I2's
    /// "stuck half-way" written into the code.
    /// </summary>
    internal sealed class MachineSpec<S, E> where S : struct, Enum where E : struct, Enum
    {
        /// <summary>One state's row.</summary>
        internal readonly struct StateRow
        {
            /// <summary>Seconds a run may stay in it; +infinity only for a terminal or resting state.</summary>
            public readonly float Timeout;
            /// <summary>Where a run goes when the timeout passes.</summary>
            public readonly S OnTimeout;
            /// <summary>Nothing follows it (no outgoing transition, no timeout).</summary>
            public readonly bool Terminal;
            /// <summary>A state a run may rest in without a timeout (the casualty machine's "on duty"); it still has transitions out.</summary>
            public readonly bool Resting;
            /// <summary>Its name in Traditional Chinese, for the journal and cwp_board why ("退下").</summary>
            public readonly string Zh;

            /// <summary>Builds a row.</summary>
            public StateRow(float timeout, S onTimeout, bool terminal, bool resting, string zh)
            {
                Timeout = timeout;
                OnTimeout = onTimeout;
                Terminal = terminal;
                Resting = resting;
                Zh = zh ?? "";
            }

            /// <summary>The state has a finite timeout.</summary>
            public bool Timed => !Terminal && !Resting && !float.IsInfinity(Timeout) && !float.IsNaN(Timeout);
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

            /// <summary>Starts a spec named <paramref name="specName"/> whose runs begin in <paramref name="startState"/>.</summary>
            internal Builder(string specName, S startState)
            {
                name = specName ?? "";
                start = startState;
            }

            /// <summary>A timed state: after <paramref name="timeout"/> seconds in it a run goes to <paramref name="onTimeout"/>.</summary>
            public Builder State(S state, string zh, float timeout, S onTimeout)
            {
                rows[state] = new StateRow(timeout, onTimeout, false, false, zh);
                return this;
            }

            /// <summary>A resting state: no timeout, but it has transitions out (validated).</summary>
            public Builder Resting(S state, string zh)
            {
                rows[state] = new StateRow(float.PositiveInfinity, state, false, true, zh);
                return this;
            }

            /// <summary>A terminal state: no timeout, no transition out.</summary>
            public Builder Terminal(S state, string zh)
            {
                rows[state] = new StateRow(float.PositiveInfinity, state, true, false, zh);
                return this;
            }

            /// <summary>Event <paramref name="ev"/> in <paramref name="from"/> leads to <paramref name="to"/>.</summary>
            public Builder On(S from, E ev, S to)
            {
                on[(from, ev)] = to;
                return this;
            }

            /// <summary>The finished, read-only spec (not yet validated: ask <see cref="Validate"/>).</summary>
            public MachineSpec<S, E> Build() => new MachineSpec<S, E>(name, start, rows, on);
        }

        /// <summary>The spec's name ("傷兵").</summary>
        public readonly string Name;
        /// <summary>The state every run begins in.</summary>
        public readonly S Start;
        /// <summary>The rows, by state.</summary>
        private readonly Dictionary<S, StateRow> rows;
        /// <summary>The transitions.</summary>
        private readonly Dictionary<(S, E), S> on;

        /// <summary>Copies the builder's tables (the builder can't change a built spec).</summary>
        private MachineSpec(string name, S start, Dictionary<S, StateRow> rows, Dictionary<(S, E), S> on)
        {
            Name = name;
            Start = start;
            this.rows = new Dictionary<S, StateRow>(rows);
            this.on = new Dictionary<(S, E), S>(on);
        }

        /// <summary>Begins a spec named <paramref name="name"/> starting in <paramref name="start"/>.</summary>
        public static Builder Define(string name, S start) => new Builder(name, start);

        /// <summary>The row of a state (false: the state has none, which <see cref="Validate"/> reports).</summary>
        public bool TryRow(S state, out StateRow row) => rows.TryGetValue(state, out row);

        /// <summary>Where event <paramref name="ev"/> leads from <paramref name="from"/> (false: it doesn't apply there).</summary>
        public bool TryNext(S from, E ev, out S to) => on.TryGetValue((from, ev), out to);

        /// <summary>A state's Traditional Chinese name (its enum name when it has no row).</summary>
        public string Words(S state) => rows.TryGetValue(state, out var row) && row.Zh.Length > 0 ? row.Zh : state.ToString();

        /// <summary>
        /// Checks the spec: every value of S has a row; a timed state's timeout is finite and positive and goes to a state
        /// with a row; a terminal state has no transition out; every state is reachable from the start; from every state that
        /// isn't terminal or resting a terminal or resting state can be reached. Null when it holds, else one Traditional
        /// Chinese line naming the first problem.
        /// </summary>
        public string Validate()
        {
            var all = ((S[])Enum.GetValues(typeof(S))).Distinct().ToList();
            foreach (var s in all)
            {
                if (!rows.TryGetValue(s, out var row)) { return $"狀態機「{Name}」：狀態 {s} 沒有列"; }
                if (row.Terminal || row.Resting) { continue; }
                if (float.IsInfinity(row.Timeout) || float.IsNaN(row.Timeout) || row.Timeout <= 0f) { return $"狀態機「{Name}」：{Words(s)} 沒有有限的逾時"; }
                if (!rows.ContainsKey(row.OnTimeout)) { return $"狀態機「{Name}」：{Words(s)} 逾時後去的 {row.OnTimeout} 沒有列"; }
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
