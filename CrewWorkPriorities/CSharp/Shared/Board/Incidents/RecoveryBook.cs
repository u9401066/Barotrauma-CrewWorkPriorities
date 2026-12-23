// contract 2.22.5 C0 (SPEC-2.22.5 §3.2, §4.2); K2 bodies. Frozen surface: every public member's name and signature. Board
// layer: names no feature; App/Wiring.cs connects Builders, Probe, Quiet and SayDone. The checklists themselves (arming,
// items, signals, lines) are in RecoveryBook.Lists.cs and RecoveryBook.Lines.cs; this part is the surface and the
// once-a-second tick (a hot path: tools/hotpaths.txt, so no lambda, LINQ or allocation in Tick's body).
// C0 deviation from §4.2: the spec names both a delegate and a counter "Completed"; the delegate (the merged radio line) is
// SayDone here, the counter keeps the name Completed. K2: SayDone gets the incident's speech key ("breach:<hull>",
// "fire:<hull>", "vessel:<sub>"), so the feature names it in the speech language.
// Ref R58 (idea only): the fire service's "overhaul" and "return to service" after "under control"; Ref R59 (idea only):
// damage-control boundaries set during a casualty are removed only after it is controlled.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 收尾 (2.22.5 §3.2, design 回到備戰): one checklist per incident that reached Contained, run by its own small machine
    /// (RecoveryMachine, keyed by incident kind and key). Items are probed once a second; a pending item raises the existing
    /// publisher of its kind by Rest points (<see cref="Points"/>) instead of owning any work; the list completes with one
    /// line when every gate item is Done or Waived.
    /// </summary>
    internal static partial class RecoveryBook
    {
        /// <summary>Builds the items of one incident's checklist (the feature's builder; <paramref name="since"/>: the incident's Detected time).</summary>
        public delegate void Builder(int incidentKey, double since, List<ChecklistItem> into);

        /// <summary>The item builders by incident kind (App/Wiring.cs: Recovery.Build per kind; self-check: one per kind).</summary>
        public static readonly Dictionary<IncidentKind, Builder> Builders = new Dictionary<IncidentKind, Builder>();
        /// <summary>The item probe (App/Wiring.cs: Recovery.Probe); null: no item moves.</summary>
        public static Func<RecoveryItemKind, int, ItemProbe> Probe;
        /// <summary>The ship is quiet for recovery (App/Wiring.cs: ShipSignalSource.RecoveryQuiet, §3.2 "Quiet"); null: never quiet.</summary>
        public static Func<bool> Quiet;
        /// <summary>Says the merged "收尾完成，回到備戰" line for what completed (App/Wiring.cs: Recovery.SayDone; K2: the incident's speech key); null: silent.</summary>
        public static Action<string> SayDone;

        /// <summary>Checklists opened this round.</summary>
        public static int Opened { get => Mine.Opened; private set => Mine.Opened = value; }
        /// <summary>Checklists completed this round.</summary>
        public static int Completed { get => Mine.Completed; private set => Mine.Completed = value; }
        /// <summary>Checklists that went Overdue this round.</summary>
        public static int Overdue { get => Mine.Overdue; private set => Mine.Overdue = value; }
        /// <summary>Checklists that gave up (Overdue → Retired) this round.</summary>
        public static int GaveUp { get => Mine.GaveUp; private set => Mine.GaveUp = value; }
        /// <summary>The item kind most often stuck this round, in words ("" none).</summary>
        public static string TopStuck { get => Mine.TopStuck; private set => Mine.TopStuck = value; }

        /// <summary>The time slot of the tick (§11: ≤ 0.2 ms a second with ≤ 6 open checklists; the 效能 line).</summary>
        private static readonly Perf.Slot perf = Perf.Own("收尾");
        /// <summary>The live checklists by run key (<see cref="RunKey"/>).</summary>
        private static Dictionary<int, Checklist> lists => Mine.lists;
        /// <summary>Scratch: the live checklists in the order they are stepped this second.</summary>
        private static List<Checklist> order => Mine.order;
        /// <summary>Scratch: the run keys whose checklists end this second.</summary>
        private static List<int> ended => Mine.ended;
        /// <summary>The tick counter (an item is probed once per tick however many checklists list it).</summary>
        private static ref long tick => ref Mine.tick;

        /// <summary>The module: its round reset.</summary>
        internal static Module Register() => new Module("收尾")
        {
            Reset = Reset,
        };

        /// <summary>
        /// Once a second (phase 4, after ShipMode.Tick; the lazy chain at the same point): open a checklist per incident that
        /// reached Contained, build the signals, step each run, probe its open items, complete or give up. Only while
        /// &lt;IncidentFixes recovery&gt; is on (off: every checklist ends at once, nothing is said).
        /// </summary>
        public static void Tick(double now)
        {
            if (!Fixes.IncidentRecovery.On)
            {
                if (lists.Count > 0 || shared.Count > 0) { EndAll(); }
                return;
            }
            long started = Perf.Begin();
            tick++;
            if (lists.Count == 0) { EnsureMachine(); }
            if (machine.Problem == null)
            {
                bool quiet = Quiet != null && Quiet();
                Observe(now);
                ClearActive();
                order.Clear();
                foreach (var list in lists.Values) { order.Add(list); }
                ended.Clear();
                for (int i = 0; i < order.Count; i++) { StepList(order[i], quiet, now); }
                for (int i = 0; i < ended.Count; i++) { Remove(ended[i], now); }
            }
            Perf.End(perf, started);
        }

        /// <summary>Rest-layer points for a publisher of <paramref name="kind"/>: Weights.RecoveryPoints while a Running/Overdue list has such an item pending, else 0.</summary>
        public static float Points(RecoveryItemKind kind)
        {
            int k = (int)kind;
            return k >= 0 && k < activeKinds.Length && activeKinds[k] > 0 ? Weights.Default.RecoveryPoints : 0f;
        }

        /// <summary>An item of (<paramref name="kind"/>, <paramref name="subject"/>) is pending in an open (Running or Overdue) checklist.</summary>
        public static bool Pending(RecoveryItemKind kind, int subject) =>
            shared.TryGetValue((kind, subject), out var s) && s.Active && !RecoveryItems.Settled(s.Item.Status);

        /// <summary>Adds every live checklist (its incident kind, key and state) to <paramref name="into"/>.</summary>
        public static void Of(List<(IncidentKind Kind, int Key, RecoveryState State)> into)
        {
            if (into == null || machine == null) { return; }
            foreach (var list in lists.Values)
            {
                if (machine.TryGet(list.Run, out var run)) { into.Add((list.Kind, list.Key, run.State)); }
            }
        }

        /// <summary>Adds the items of one incident's checklist to <paramref name="into"/> (none: no such list).</summary>
        public static void ItemsOf(IncidentKind kind, int key, List<ChecklistItem> into)
        {
            if (into == null || !lists.TryGetValue(RunKey(kind, key), out var list)) { return; }
            foreach (var k in list.Items)
            {
                if (shared.TryGetValue(k, out var s)) { into.Add(s.Item); }
            }
        }

        /// <summary>
        /// The round line "收尾：事故 N，完成 a、逾時放棄 b、進行中 c（最常卡：…）" ("" none this round); the door part
        /// "；重開門 r（玩家動過略過 p）" is the feature's (Outcomes.RecoveryReport appends Recovery's).
        /// </summary>
        public static string RoundLine()
        {
            if (Opened == 0) { return ""; }
            int live = 0;
            foreach (var list in lists.Values)
            {
                if (machine != null && machine.TryGet(list.Run, out var run) && run.State != RecoveryState.Complete && run.State != RecoveryState.Retired) { live++; }
            }
            return $"收尾：事故 {Opened}，完成 {Completed}、逾時放棄 {GaveUp}、進行中 {live}{(TopStuck.Length > 0 ? $"（最常卡：{TopStuck}）" : "")}";
        }

        /// <summary>Round start: forgets every checklist and the counts; the machine is rebuilt when recoverydeadline changed.</summary>
        public static void Reset()
        {
            EndAll();
            Opened = 0;
            Completed = 0;
            Overdue = 0;
            GaveUp = 0;
            TopStuck = "";
            Array.Clear(stuck, 0, stuck.Length);
            covered.Clear();
            MaxUnquiet = 0;
            for (int i = 0; i < lastContained.Length; i++) { lastContained[i] = -1; }
            if (machine != null && machineDeadline != Fixes.RecoveryDeadline.Value) { BuildMachine(Fixes.RecoveryDeadline.Value); }
            else { machine?.Reset(); }
        }

        /// <summary>The run key of an incident: its kind in the high bits, its entity id (a ushort) in the low 16.</summary>
        internal static int RunKey(IncidentKind kind, int key) => ((int)kind << 16) | (key & 0xFFFF);

        /// <summary>Self-check (a): a checklist was opened this round for this incident.</summary>
        internal static bool Covers(IncidentKind kind, int key) => covered.Contains(RunKey(kind, key));

        /// <summary>Self-check (e): the longest a checklist stayed Running or Overdue while the ship was not quiet this round (s).</summary>
        internal static double MaxUnquiet { get => Mine.MaxUnquiet; private set => Mine.MaxUnquiet = value; }

        /// <summary>Self-check: how many checklists are live now.</summary>
        internal static int Live => lists.Count;
    }
}
