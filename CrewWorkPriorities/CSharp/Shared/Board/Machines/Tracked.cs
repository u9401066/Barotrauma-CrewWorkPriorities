// contract 2.22.0 (base commit). Owner after fan-out: P4 behaviour (its first user, the casualty machine). Frozen for P3: the
// I2 monitor reads every tracked machine through MachineWatch.Overdue. 2.22.4 C0 (SPEC-2.22.4 §3.8, §4.3): Check (the
// transition-time invariant), Violations and Blocked are frozen surface; owner after fan-out: K2 (K3 sets Breach/Fire's Check).
// 2.22.4 K2: the problem comes from MachineCatalog.Problem (rules 1-8); Alarms (a machine whose horizons the I2 monitor
// reads), TimingOut (a Check knows a timeout from an event), Set (the lease mirror's forced write), Silent, PastHorizon.
// 2.22.4 review (machines-2, incidents-3): Excused, a run its owner declared a reason for (a hazard nobody is sent to on
// purpose) is not raised by I2; the spec and the machine checker are unchanged. (experience-5) KeyStep: which changes of a
// KeyLines machine stay key lines (the rest Board detail), at most KeyCap a run and the first of a same-second chain only.
// 2.26.0: TimeoutWhy, that same declared reason in the line of the timeout it explains.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="MachineWatch"/> asks of every tracked machine, whatever its state and event types.</summary>
    internal interface ITracked
    {
        /// <summary>The machine's name ("傷兵").</summary>
        string Name { get; }

        /// <summary>The spec's problem (<see cref="MachineSpec{S, E}.Validate"/>), or null when it holds.</summary>
        string Problem { get; }

        /// <summary>How many runs are live.</summary>
        int Count { get; }

        /// <summary>Adds every live run past its state's timeout at <paramref name="now"/> to <paramref name="into"/>.</summary>
        void Overdue(double now, List<MachineLate> into);

        /// <summary>Round start: forgets every run.</summary>
        void Reset();

        /// <summary>2.22.4: invariant violations this round (Tracked.Check).</summary>
        int Violations { get; }

        /// <summary>2.22.4: events this round held back by a dwell.</summary>
        int Blocked { get; }

        /// <summary>2.22.4: the I2 monitor reads its runs' horizons (false: the machine's own owner watches them).</summary>
        bool Alarms { get; }
    }

    /// <summary>
    /// A state machine with one run per key (a bot, an item; 2.22 design §3.3), on the board's layer: every transition is
    /// a journal line ("[CWP 狀態] 傷兵 Liza：退下 → 治療中（抵達）"), and a run that stays in a state past its timeout is
    /// seen by the I2 monitor (<see cref="MachineWatch"/>). The rules are the pure <see cref="MachineSpec{S, E}"/>; this keeps
    /// the runs and says what happened.
    /// </summary>
    internal sealed class Tracked<S, E> : ITracked where S : struct, Enum where E : struct, Enum
    {
        /// <summary>One run and the name of who or what it is about.</summary>
        private struct Entry
        {
            /// <summary>The run.</summary>
            public MachineRun<S> Run;
            /// <summary>Who it is about, for the journal ("Liza Donovan").</summary>
            public string Who;
            /// <summary>Changes of this run printed as key lines so far (<see cref="KeyStep"/>).</summary>
            public int Keys;
            /// <summary>Game seconds of the last change of this run (a change in the same second is a chained one).</summary>
            public double ChangedAt;
        }

        /// <summary>The most changes of one run printed as key lines when <see cref="KeyStep"/> is set (the rest are detail).</summary>
        private const int KeyCap = 3;

        /// <summary>The rules.</summary>
        public readonly MachineSpec<S, E> Spec;
        /// <summary>The live runs, by key.</summary>
        private readonly Dictionary<int, Entry> runs = new Dictionary<int, Entry>();

        /// <summary>The journal tag of its lines ("狀態"; 2.22.2: the incident book's "事故").</summary>
        private readonly string tag;
        /// <summary>2.22.4: the invariant problems already said this round (one line per distinct text).</summary>
        private readonly HashSet<string> violationsSaid = new HashSet<string>();

        /// <summary>
        /// Builds the tracker of <paramref name="spec"/>, validates it and registers it with <see cref="MachineWatch"/>; its
        /// journal lines go under <paramref name="tag"/> (2.22.2 C0: a parameter, "狀態" as before).
        /// </summary>
        public Tracked(MachineSpec<S, E> spec, string tag = "狀態")
        {
            Spec = spec ?? throw new ArgumentNullException(nameof(spec));
            this.tag = tag ?? "狀態";
            Problem = MachineCatalog.Problem(spec);
            MachineWatch.Register(this);
        }

        /// <summary>The spec's name.</summary>
        public string Name => Spec.Name;

        /// <summary>Its lines are key lines (printed whatever &lt;Board log&gt; says; 2.22.2: the incident book's), not board detail.</summary>
        public bool KeyLines { get; init; }

        /// <summary>
        /// 2.22.4 review (experience-5, SPEC §14 risk table: "key lines only on state change; Detail tier for chains; per-run
        /// caps"): with <see cref="KeyLines"/>, a change (from, to) is a key line only when this says so, it is not chained
        /// onto a change of the same run in the same second, and the run has had fewer than <see cref="KeyCap"/>; every other
        /// change is Board detail (still in the journal). Null: every change is a key line (2.22.2's enemy vessel).
        /// </summary>
        public Func<S, S, bool> KeyStep { get; init; }

        /// <summary>
        /// 2.22.4 (§3.8): the transition-time invariant: (key, from, to) → the problem's text, or null when it holds. Asked on
        /// every applied change; a violation is one "[CWP 狀態] 不變式：…" problem line per distinct text per round and a count,
        /// and the change is still applied (stability over purity). Null: no invariant.
        /// </summary>
        public Func<int, S, S, string> Check { get; init; }

        /// <summary>
        /// 2.22.4 K2: the I2 monitor reads this machine's horizons (default true). False for the crew members' machine and the
        /// lease mirror: a Watched horizon there is a long lease or a long walk, which the lease sweep's watchdog and expiry
        /// already watch; their runs past a horizon are counted in the round line instead of a red line.
        /// </summary>
        public bool Alarms { get; init; } = true;

        /// <summary>
        /// 2.22.4 review (machines-2, incidents-3): the run of this key is held on purpose by a reason its owner declared (the
        /// breach and fire incidents: a Deferred reason, "壓載艙或氣閘，只影響浮力", "關門悶熄"…), so I2 does not raise it past
        /// its horizon (the incident's own I1 rule reads the same reason). Null: no run is excused.
        /// </summary>
        public Func<int, bool> Excused { get; init; }

        /// <summary>
        /// 2.26.0: why this key's run was let run into its timeout (null or empty: no reason, "逾時" alone): it stands in the line
        /// ("逾時：只影響浮力，先處理別的"), and a wait on purpose is detail, not a key line.
        /// </summary>
        public Func<int, string> TimeoutWhy { get; init; }

        /// <summary>
        /// 2.22.4 K2: no journal line of its own (the lease mirror: the lease's own journal already says every write, so
        /// the mirror would only say it twice). Violations and illegal writes are still reported.
        /// </summary>
        public bool Silent { get; init; }

        /// <summary>2.22.4 K2: the change being checked (Check is running) came from a timeout, not an event.</summary>
        public bool TimingOut { get; private set; }

        /// <summary>2.22.4: invariant violations this round.</summary>
        public int Violations { get; private set; }

        /// <summary>2.22.4: events this round that had a transition but were held back by the state's dwell.</summary>
        public int Blocked { get; private set; }

        /// <summary>The spec's problem, found once when the tracker was built (null: it holds).</summary>
        public string Problem { get; }

        /// <summary>How many runs are live.</summary>
        public int Count => runs.Count;

        /// <summary>A run for this key is live.</summary>
        public bool Has(int key) => runs.ContainsKey(key);

        /// <summary>The run of this key (false: none).</summary>
        public bool TryGet(int key, out MachineRun<S> run)
        {
            bool found = runs.TryGetValue(key, out var e);
            run = e.Run;
            return found;
        }

        /// <summary>Starts a run for this key in the spec's start state (a live one is started again), with a journal line.</summary>
        public void Begin(int key, string who, double now, string why = null)
        {
            runs[key] = new Entry { Run = Machine.Begin(Spec, now), Who = who ?? "", ChangedAt = double.NegativeInfinity };
            if (!Silent) { Journal.Note(tag, $"{Spec.Name} {who}：開始 {Spec.Words(Spec.Start)}{(string.IsNullOrEmpty(why) ? "" : $"（{why}）")}", KeyLines); }
        }

        /// <summary>
        /// Steps the run of this key with an event (or none) at <paramref name="now"/>: a change of state is one journal line
        /// with the event or "逾時". Returns the state after the step and whether it changed (false, false: no run for the key).
        /// </summary>
        public (S State, bool Changed, bool TimedOut) Step(int key, E? ev, double now, string why = null) => Step(key, ev, now, why, null);

        /// <summary>
        /// As <see cref="Step(int, E?, double, string)"/>, the reason worked out from the state it changes into (2.22.2: the
        /// incident book's source says why a vessel went from Working to Contained; asked only on a change).
        /// </summary>
        public (S State, bool Changed, bool TimedOut) Step(int key, E? ev, double now, Func<S, string> whyOf) => Step(key, ev, now, null, whyOf);

        /// <summary>The step: a change of state is one journal line with the reason, the event or "逾時".</summary>
        private (S State, bool Changed, bool TimedOut) Step(int key, E? ev, double now, string why, Func<S, string> whyOf)
        {
            if (!runs.TryGetValue(key, out var e)) { return (default, false, false); }
            var (next, timedOut) = Machine.Step(Spec, e.Run, ev, now);
            if (EqualityComparer<S>.Default.Equals(next, e.Run.State))
            {
                if (ev.HasValue && Spec.TryNext(e.Run.State, ev.Value, out var held) && !EqualityComparer<S>.Default.Equals(held, e.Run.State)) { Blocked++; }
                return (next, false, false);
            }
            if (!Silent)
            {
                if (!timedOut && whyOf != null) { why = whyOf(next); }
                string meant = timedOut ? TimeoutWhy?.Invoke(key) ?? "" : "";
                string cause = meant.Length > 0 ? $"逾時：{meant}" : timedOut ? "逾時" : string.IsNullOrEmpty(why) ? ev?.ToString() ?? "" : why;
                Journal.Note(tag, $"{Spec.Name} {e.Who}：{Spec.Words(e.Run.State)} → {Spec.Words(next)}（{cause}）", meant.Length == 0 && IsKey(ref e, next, now));
            }
            e.ChangedAt = now;
            if (Check != null)
            {
                TimingOut = timedOut;
                try { Violated(Check(key, e.Run.State, next)); }
                finally { TimingOut = false; }
            }
            e.Run = new MachineRun<S>(next, now);
            runs[key] = e;
            return (next, true, timedOut);
        }

        /// <summary>Whether this change of the run is a key line (<see cref="KeyStep"/>); counts it when it is.</summary>
        private bool IsKey(ref Entry e, S next, double now)
        {
            if (!KeyLines) { return false; }
            if (KeyStep == null) { return true; }
            if (!KeyStep(e.Run.State, next) || e.Keys >= KeyCap || now <= e.ChangedAt) { return false; }
            e.Keys++;
            return true;
        }

        /// <summary>
        /// 2.22.4 K2: puts the run of this key in <paramref name="state"/> without the table (the lease mirror applying a
        /// write its table doesn't allow: stability over purity), with a journal line; no run: one is begun first. The
        /// invariant is not asked (the caller reports the write itself).
        /// </summary>
        public void Set(int key, S state, double now, string who, string why)
        {
            if (!runs.TryGetValue(key, out var e)) { e = new Entry { Run = Machine.Begin(Spec, now), Who = who ?? "" }; }
            if (!EqualityComparer<S>.Default.Equals(e.Run.State, state))
            {
                if (!Silent) { Journal.Note(tag, $"{Spec.Name} {e.Who}：{Spec.Words(e.Run.State)} → {Spec.Words(state)}（{why}）", KeyLines); }
                e.Run = new MachineRun<S>(state, now);
            }
            runs[key] = e;
        }

        /// <summary>
        /// 2.22.5 review (recovery-4): moves the time the run of this key entered its current state back to
        /// <paramref name="since"/> (a time budget kept across leaving the state and coming back); later only, nothing is said.
        /// </summary>
        public void Backdate(int key, double since)
        {
            if (!runs.TryGetValue(key, out var e) || !(since < e.Run.Since)) { return; }
            e.Run = new MachineRun<S>(e.Run.State, since);
            runs[key] = e;
        }

        /// <summary>Ends the run of this key (the bot left, the round ended); nothing is said.</summary>
        public void End(int key) => runs.Remove(key);

        /// <summary>Adds every run past its state's timeout to <paramref name="into"/> (for the I2 monitor; none when <see cref="Alarms"/> is off).</summary>
        public void Overdue(double now, List<MachineLate> into)
        {
            if (Alarms) { Late(now, into); }
        }

        /// <summary>2.22.4 K2: how many runs are past their state's horizon now (whatever <see cref="Alarms"/> says; the round line).</summary>
        public int PastHorizon(double now)
        {
            int n = 0;
            foreach (var pair in runs)
            {
                if (Machine.Overdue(Spec, pair.Value.Run, now) > 0) { n++; }
            }
            return n;
        }

        /// <summary>Adds every run past its state's timeout or horizon to <paramref name="into"/>.</summary>
        private void Late(double now, List<MachineLate> into)
        {
            foreach (var pair in runs)
            {
                var run = pair.Value.Run;
                double late = Machine.Overdue(Spec, run, now);
                if (late <= 0 || (Excused != null && Excused(pair.Key))) { continue; }
                Spec.TryRow(run.State, out var row);
                into.Add(new MachineLate(Spec.Name, pair.Key, pair.Value.Who, Spec.Words(run.State), now - run.Since, row.Timeout));
            }
        }

        /// <summary>Round start: forgets every run and the round's counts.</summary>
        public void Reset()
        {
            runs.Clear();
            Violations = 0;
            Blocked = 0;
            violationsSaid.Clear();
        }

        /// <summary>2.22.4: counts a broken invariant (null: it held) and says it once per distinct text this round.</summary>
        private void Violated(string problem)
        {
            if (string.IsNullOrEmpty(problem)) { return; }
            Violations++;
            if (violationsSaid.Add(problem)) { Log.Problem(LogArea.Board, $"[CWP 狀態] 不變式：{Spec.Name} {problem}"); }
        }
    }
}
