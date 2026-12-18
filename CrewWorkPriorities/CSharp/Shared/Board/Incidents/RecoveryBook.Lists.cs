// 2.22.5 K2 (SPEC-2.22.5 §3.2): the checklists. A list arms when its incident is seen at Contained or later (or, for a
// breach or fire, when its incident vanished in the same second the incident book counted one more contained: a hole a
// player welded before anyone arrived, a fire put out by someone else's hand, which IncidentBook retires without the
// Contained state); a recurrence on the same key merges into the live list. Items are shared by (kind, subject), Done and
// Waived gate items are sticky (a door shut again is Pending again), report items are read again each second.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The checklists' state and their once-a-second step.</summary>
    internal static partial class RecoveryBook
    {
        /// <summary>One incident's checklist.</summary>
        private sealed class Checklist
        {
            /// <summary>The incident's kind.</summary>
            public IncidentKind Kind;
            /// <summary>The incident's key (a hull id; the vessel's sub id).</summary>
            public int Key;
            /// <summary>The run key (<see cref="RunKey"/>).</summary>
            public int Run;
            /// <summary>The incident's Detected time (first seen in the incident book).</summary>
            public double Since;
            /// <summary>In words for the lines ("破洞 機艙").</summary>
            public string Who = "";
            /// <summary>The items it lists, by (kind, subject), in the order they were built.</summary>
            public readonly List<(RecoveryItemKind Kind, int Subject)> Items = new List<(RecoveryItemKind, int)>();
            /// <summary>The hulls it covers (the incident's own and its Survey subjects): a same-kind incident there is a relapse.</summary>
            public readonly HashSet<int> Hulls = new HashSet<int>();
            /// <summary>When it first started Running (NaN: not yet).</summary>
            public double FirstRun = double.NaN;
            /// <summary>When its items are built again while Armed.</summary>
            public double NextBuild;
            /// <summary>Since when it has been Running or Overdue with the ship not quiet (NaN: not so).</summary>
            public double UnquietSince = double.NaN;
            /// <summary>This second's signals (the transition invariant reads them).</summary>
            public RecoverySignals Signals;
            /// <summary>2.22.5 review (recovery-4): seconds worked (Running and Overdue) before the last Hold.</summary>
            public double Spent;
            /// <summary>2.22.5 review (recovery-4): when the current stint of work began (NaN: not working).</summary>
            public double WorkFrom = double.NaN;
            /// <summary>2.22.5 review (recovery-4): counted in <see cref="Overdue"/> already (once per list).</summary>
            public bool CountedOverdue;
            /// <summary>2.22.5 review (recovery-3): the relapse signal last second (a new relapse reopens the Done gate items).</summary>
            public bool WasRelapsed;
            /// <summary>2.22.5 recheck 2 (r2a-5): contained again while this list lingered Complete (NaN: no): a new list arms when it ends.</summary>
            public double ArmAgain = double.NaN;
        }

        /// <summary>One item, shared by every checklist that lists it.</summary>
        private sealed class SharedItem
        {
            /// <summary>The item now.</summary>
            public ChecklistItem Item;
            /// <summary>How many live checklists list it.</summary>
            public int Refs;
            /// <summary>A Running or Overdue checklist lists it this second (Pending and Points read it).</summary>
            public bool Active;
            /// <summary>The tick it was last probed.</summary>
            public long Probed;
        }

        /// <summary>What the book remembers of an incident it saw: its state last second, when it was first seen, the tick it was seen.</summary>
        private struct Seen
        {
            /// <summary>The state last seen.</summary>
            public IncidentState State;
            /// <summary>When it was first seen (≈ Detected).</summary>
            public double First;
            /// <summary>The tick it was last seen.</summary>
            public long Tick;
        }

        /// <summary>Items are built again this often while a checklist is Armed (s).</summary>
        private const double RebuildEvery = 5.0;
        /// <summary>The kinds of incident, in the order they are observed.</summary>
        private static readonly IncidentKind[] Kinds = { IncidentKind.EnemyVessel, IncidentKind.Breach, IncidentKind.Fire };
        /// <summary>The number of item kinds (the per-kind counters' length).</summary>
        private static readonly int ItemKinds = Enum.GetValues(typeof(RecoveryItemKind)).Length;

        /// <summary>The tracker (built from the catalog's factory, CWP103; rebuilt when recoverydeadline changed and no list is live).</summary>
        private static Tracked<RecoveryState, RecoveryEvent> machine;
        /// <summary>The deadline the tracker was built with.</summary>
        private static float machineDeadline;
        /// <summary>The items by (kind, subject).</summary>
        private static readonly Dictionary<(RecoveryItemKind, int), SharedItem> shared = new Dictionary<(RecoveryItemKind, int), SharedItem>();
        /// <summary>The incidents seen, by run key.</summary>
        private static readonly Dictionary<int, Seen> seen = new Dictionary<int, Seen>();
        /// <summary>Scratch: one kind's live incidents.</summary>
        private static readonly List<(int Key, IncidentState State)> incidents = new List<(int, IncidentState)>();
        /// <summary>The open (Detected..Working) incidents' keys of each kind this second (relapses on a list's hulls).</summary>
        private static readonly List<int>[] openKeys = { new List<int>(), new List<int>(), new List<int>() };
        /// <summary>Scratch: incidents gone from the book this second (run key, first seen, state last seen).</summary>
        private static readonly List<(int Run, double First, IncidentState State)> vanished = new List<(int, double, IncidentState)>();
        /// <summary>Scratch: the items a builder gives.</summary>
        private static readonly List<ChecklistItem> built = new List<ChecklistItem>();
        /// <summary>Pending items of each kind in Running/Overdue lists this second.</summary>
        private static readonly int[] activeKinds = new int[ItemKinds];
        /// <summary>How often each item kind was left undone when a list went Overdue or gave up this round.</summary>
        private static readonly int[] stuck = new int[ItemKinds];
        /// <summary>The incidents a list was opened for this round (run keys; self-check a).</summary>
        private static readonly HashSet<int> covered = new HashSet<int>();
        /// <summary>IncidentBook's contained count of each kind last second (−1: not read yet this round).</summary>
        private static readonly int[] lastContained = { -1, -1, -1 };

        /// <summary>The tracker, built on first use.</summary>
        private static void EnsureMachine()
        {
            float deadline = Fixes.RecoveryDeadline.Value;
            if (machine == null || machineDeadline != deadline) { BuildMachine(deadline); }
        }

        /// <summary>Builds the tracker for a deadline (registers it with MachineWatch); a spec that doesn't hold is one red line and recovery stays off.</summary>
        private static void BuildMachine(float deadline)
        {
            machine = new Tracked<RecoveryState, RecoveryEvent>(RecoveryMachine.Spec(deadline)) { Check = Invariant };
            machineDeadline = deadline;
            if (machine.Problem != null) { Log.Problem(LogArea.Damage, $"[CWP 收尾] 狀態機不成立：{machine.Problem} → 不做收尾"); }
        }

        /// <summary>
        /// The incident book this second: a list opens for every incident newly at Contained or later without one; the open
        /// ones are kept for the relapse signal; a breach or fire gone in the second the book counted it contained opens one too.
        /// </summary>
        private static void Observe(double now)
        {
            for (int k = 0; k < Kinds.Length; k++)
            {
                var kind = Kinds[k];
                openKeys[k].Clear();
                if (!IncidentBook.Enabled(kind)) { continue; }
                incidents.Clear();
                IncidentBook.Of(kind, incidents);
                int fresh = 0;
                foreach (var (key, state) in incidents)
                {
                    int run = RunKey(kind, key);
                    bool had = seen.TryGetValue(run, out var before);
                    if (!had) { before = new Seen { State = state, First = now }; }
                    // 2.22.5 review (recovery-1): a list arms on a fresh containment only (first seen contained, or open last
                    // second), never again merely because the list completed or gave up while the incident stays in the book.
                    bool contained = !Open(state) && (!had || Open(before.State));
                    if (Open(state)) { openKeys[k].Add(key); }
                    else if (contained) { fresh++; }
                    seen[run] = new Seen { State = state, First = before.First, Tick = tick };
                    if (!contained) { continue; }
                    if (!lists.TryGetValue(run, out var old)) { Arm(kind, key, before.First, now, "事故已控制"); }
                    else if (machine.TryGet(run, out var r) && r.State == RecoveryState.Complete) { old.ArmAgain = before.First; }
                }
                if (kind != IncidentKind.EnemyVessel) { VanishedContained(kind, k, fresh, now); }
            }
            vanished.Clear();
            foreach (var pair in seen)
            {
                if (pair.Value.Tick != tick) { vanished.Add((pair.Key, pair.Value.First, pair.Value.State)); }
            }
            foreach (var v in vanished) { seen.Remove(v.Run); }
        }

        /// <summary>
        /// A breach or fire incident retired straight from an open state while IncidentBook counted one more contained than the
        /// incidents seen reaching Contained this second (its "contained by someone else's hand"): a list opens for each such
        /// incident (APPROX A37: when two vanish in one second and only one was contained, both get a list; the probes and the
        /// restore conditions still guard every action).
        /// </summary>
        private static void VanishedContained(IncidentKind kind, int k, int fresh, double now)
        {
            int count = IncidentBook.Counts(kind).Contained;
            int extra = lastContained[k] < 0 || count < lastContained[k] ? 0 : count - lastContained[k] - fresh;
            lastContained[k] = count;
            if (extra <= 0) { return; }
            foreach (var pair in seen)
            {
                if ((pair.Key >> 16) != (int)kind || pair.Value.Tick == tick || !Open(pair.Value.State) || lists.ContainsKey(pair.Key)) { continue; }
                vanished.Add((pair.Key, pair.Value.First, pair.Value.State));
            }
            foreach (var v in vanished) { Arm(kind, v.Run & 0xFFFF, v.First, now, "事故已由別人處理掉"); }
            vanished.Clear();
        }

        /// <summary>An incident state with the incident still open (Detected, Unstaffed, Assigned, Working).</summary>
        private static bool Open(IncidentState state) =>
            state == IncidentState.Detected || state == IncidentState.Unstaffed || state == IncidentState.Assigned || state == IncidentState.Working;

        /// <summary>Opens a checklist for an incident (Armed), builds its items and says nothing yet (the journal has the machine's line).</summary>
        private static void Arm(IncidentKind kind, int key, double since, double now, string why)
        {
            int run = RunKey(kind, key);
            var list = new Checklist { Kind = kind, Key = key, Run = run, Since = since, NextBuild = now + RebuildEvery, Who = WhoOf(kind, key) };
            if (kind != IncidentKind.EnemyVessel) { list.Hulls.Add(key); }
            lists[run] = list;
            covered.Add(run);
            Opened++;
            machine.Begin(run, list.Who, now, why);
            Rebuild(list);
        }

        /// <summary>The list's items from its builder, merged into the shared items (status kept; a door shut again is Pending again;
        /// r3a-2: a passing waive, r4b-2: a ship-wide Done gate, is asked again when this list newly takes it or is <paramref name="ready"/>).</summary>
        private static void Rebuild(Checklist list, bool ready = false)
        {
            built.Clear();
            if (Builders.TryGetValue(list.Kind, out var builder) && builder != null) { builder(list.Key, list.Since, built); }
            foreach (var item in built)
            {
                var k = (item.Kind, item.Subject);
                if (!shared.TryGetValue(k, out var s))
                {
                    s = new SharedItem { Item = item };
                    shared[k] = s;
                }
                else if (item.Status == ItemStatus.Waived && (!RecoveryItems.Settled(s.Item.Status) || s.Item.Transient))
                {
                    s.Item.Status = ItemStatus.Waived;
                    s.Item.Why = item.Why;
                    s.Item.Transient = false;
                }
                else if ((ready || !list.Items.Contains(k)) && (s.Item.Transient && s.Item.Status == ItemStatus.Waived || ShipWideDone(s, k))) { Retry(s, "再確認"); }
                else if (item.Kind == RecoveryItemKind.Doors && s.Item.Status == ItemStatus.Done && item.Status == ItemStatus.Pending)
                {
                    s.Item.Status = ItemStatus.Pending;
                    s.Item.Have = 0;
                }
                if (item.Class == ItemClass.Gate) { s.Item.Class = ItemClass.Gate; }
                if (!list.Items.Contains(k))
                {
                    list.Items.Add(k);
                    s.Refs++;
                }
                if (item.Kind == RecoveryItemKind.Survey) { list.Hulls.Add(item.Subject); }
            }
        }

        /// <summary>
        /// One list's second: the signals, a rebuild while Armed (and at Ready), the step, the probes while Running or Overdue,
        /// an AllDone step at once when the probes finished the gates, the lines of every change.
        /// </summary>
        private static void StepList(Checklist list, bool quiet, double now)
        {
            if (!machine.TryGet(list.Run, out var run))
            {
                ended.Add(list.Run);
                return;
            }
            var state = IncidentBook.State(list.Kind, list.Key);
            if (run.State == RecoveryState.Armed && Cadence.Due(ref list.NextBuild, now, RebuildEvery)) { Rebuild(list); }
            list.Signals = Signals(list, state, quiet);
            if (list.Signals.Relapsed && !list.WasRelapsed && run.State != RecoveryState.Complete) { Reopen(list); }
            list.WasRelapsed = list.Signals.Relapsed;
            var ev = RecoveryMachine.Next(list.Signals, run.State);
            if (ev == RecoveryEvent.Ready)
            {
                Rebuild(list, ready: true);
                list.Signals = Signals(list, state, quiet);
            }
            var (to, changed, timedOut) = machine.Step(list.Run, ev, now, EventWhy(ev, list.Signals));
            if (changed) { Changed(list, run.State, to, timedOut, now); }
            if (to == RecoveryState.Running || to == RecoveryState.Overdue)
            {
                ProbeItems(list);
                list.Signals = Signals(list, state, quiet);
                if (RecoveryMachine.Next(list.Signals, to) == RecoveryEvent.AllDone)
                {
                    var from = to;
                    (to, changed, timedOut) = machine.Step(list.Run, RecoveryEvent.AllDone, now, "全部完成");
                    if (changed) { Changed(list, from, to, timedOut, now); }
                }
            }
            Unquiet(list, to, quiet, now);
            if (to == RecoveryState.Retired) { ended.Add(list.Run); }
        }

        /// <summary>This second's signals of a list (§3.2 table).</summary>
        private static RecoverySignals Signals(Checklist list, IncidentState? state, bool quiet)
        {
            bool open = state.HasValue && Open(state.Value);
            bool settled = list.Kind == IncidentKind.EnemyVessel
                ? (!state.HasValue || state == IncidentState.Recovered || state == IncidentState.Closed) && !IncidentBook.Open(IncidentKind.EnemyVessel)
                : !state.HasValue || state == IncidentState.Recovered || state == IncidentState.Closed;
            return new RecoverySignals(settled, open || OpenOnHulls(list), quiet, !IncidentBook.Enabled(list.Kind), AllGates(list));
        }

        /// <summary>Another open incident of the list's kind is on one of its hulls (a new leak or fire where it works).</summary>
        private static bool OpenOnHulls(Checklist list)
        {
            if (list.Kind == IncidentKind.EnemyVessel) { return false; }
            foreach (int key in openKeys[(int)list.Kind])
            {
                if (key != list.Key && list.Hulls.Contains(key)) { return true; }
            }
            return false;
        }

        /// <summary>Every gate item of the list is Done or Waived.</summary>
        private static bool AllGates(Checklist list)
        {
            foreach (var k in list.Items)
            {
                if (shared.TryGetValue(k, out var s) && s.Item.Class == ItemClass.Gate && !RecoveryItems.Settled(s.Item.Status)) { return false; }
            }
            return true;
        }

        /// <summary>
        /// The list's items this second (it is Running or Overdue): each probed once per tick; a gate item Done or Waived is
        /// not asked again; the pending ones count for <see cref="Points"/> and <see cref="Pending"/>.
        /// </summary>
        private static void ProbeItems(Checklist list)
        {
            foreach (var k in list.Items)
            {
                if (!shared.TryGetValue(k, out var s)) { continue; }
                s.Active = true;
                bool sticky = s.Item.Class == ItemClass.Gate && RecoveryItems.Settled(s.Item.Status);
                if (!sticky && s.Probed != tick && Probe != null)
                {
                    s.Probed = tick;
                    var p = Probe(k.Kind, k.Subject);
                    s.Item.Status = p.Status;
                    s.Item.Why = p.Why;
                    s.Item.Have = p.Have;
                    s.Item.Want = p.Want;
                    s.Item.Transient = p.Transient;
                }
                if (s.Item.Class == ItemClass.Gate && !RecoveryItems.Settled(s.Item.Status)) { activeKinds[(int)k.Kind]++; }
            }
        }

        /// <summary>Self-check (e): how long a list stayed Running or Overdue with the ship not quiet (Hold should end it the same second).</summary>
        private static void Unquiet(Checklist list, RecoveryState to, bool quiet, double now)
        {
            bool working = to == RecoveryState.Running || to == RecoveryState.Overdue;
            if (!working || quiet)
            {
                list.UnquietSince = double.NaN;
                return;
            }
            if (double.IsNaN(list.UnquietSince)) { list.UnquietSince = now; }
            MaxUnquiet = Math.Max(MaxUnquiet, now - list.UnquietSince);
        }

        /// <summary>Every item's active mark and the per-kind pending counts start the second again.</summary>
        private static void ClearActive()
        {
            Array.Clear(activeKinds, 0, activeKinds.Length);
            foreach (var s in shared.Values) { s.Active = false; }
        }

        /// <summary>
        /// A list ends: its run, its references on the shared items (an item no list lists is forgotten). 2.22.5 recheck 2
        /// (r2a-5): one contained again while it lingered Complete arms a new list now, unless the incident is open again.
        /// </summary>
        private static void Remove(int run, double now)
        {
            machine?.End(run);
            if (!lists.TryGetValue(run, out var list)) { return; }
            lists.Remove(run);
            foreach (var k in list.Items)
            {
                if (shared.TryGetValue(k, out var s) && --s.Refs <= 0) { shared.Remove(k); }
            }
            var state = double.IsNaN(list.ArmAgain) ? null : IncidentBook.State(list.Kind, list.Key);
            if (!double.IsNaN(list.ArmAgain) && !(state.HasValue && Open(state.Value))) { Arm(list.Kind, list.Key, list.ArmAgain, now, "上一張清單完成時事故又控制了"); }
        }

        /// <summary>Every list ends at once (the switch off, the round start): nothing is said or counted.</summary>
        private static void EndAll()
        {
            if (machine != null)
            {
                foreach (int run in lists.Keys) { machine.End(run); }
            }
            lists.Clear();
            shared.Clear();
            seen.Clear();
            order.Clear();
            ended.Clear();
            vanished.Clear();
            Array.Clear(activeKinds, 0, activeKinds.Length);
            foreach (var keys in openKeys) { keys.Clear(); }
        }

        /// <summary>
        /// The transition invariant (§5 K2 task 2): Complete only with every gate item Done or Waived; Running only with the
        /// incident settled and the ship quiet. Asked on every applied change with this second's signals.
        /// </summary>
        private static string Invariant(int run, RecoveryState from, RecoveryState to)
        {
            if (machine == null || machine.TimingOut || !lists.TryGetValue(run, out var list)) { return null; }
            if (to == RecoveryState.Complete && !list.Signals.AllGates) { return $"{list.Who} 完成時還有門檻項目沒做完"; }
            if (from == RecoveryState.Armed && to == RecoveryState.Running && !(list.Signals.Settled && list.Signals.Quiet)) { return $"{list.Who} 事故沒穩定或船不安靜就開始收尾"; }
            return null;
        }
    }
}
