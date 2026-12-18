// contract 2.22.5 C0 (SPEC-2.22.5 §3.2, §4.2). Owner after fan-out: K2 (the bodies). Frozen surface: every public member's
// name and signature. Board layer: names no feature; App/Wiring.cs connects Builders, Probe, Quiet and SayDone. C0 body:
// neutral (nothing tracked, no points, no line), so the C0 build behaves as 2.22.4.
// C0 deviation from §4.2: the spec names both a delegate and a counter "Completed"; the delegate (the merged radio line) is
// SayDone here, the counter keeps the name Completed.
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
    internal static class RecoveryBook
    {
        /// <summary>Builds the items of one incident's checklist (the feature's builder; <paramref name="since"/>: the incident's Detected time).</summary>
        public delegate void Builder(int incidentKey, double since, List<ChecklistItem> into);

        /// <summary>The item builders by incident kind (App/Wiring.cs: Recovery.Build per kind; self-check: one per kind).</summary>
        public static readonly Dictionary<IncidentKind, Builder> Builders = new Dictionary<IncidentKind, Builder>();
        /// <summary>The item probe (App/Wiring.cs: Recovery.Probe); null: no item moves.</summary>
        public static Func<RecoveryItemKind, int, ItemProbe> Probe;
        /// <summary>The ship is quiet for recovery (App/Wiring.cs: ShipSignalSource.RecoveryQuiet, §3.2 "Quiet"); null: never quiet.</summary>
        public static Func<bool> Quiet;
        /// <summary>Says the merged "收尾完成，回到備戰" line for what completed (App/Wiring.cs: Recovery.SayDone); null: silent.</summary>
        public static Action<string> SayDone;

        /// <summary>Checklists opened this round.</summary>
        public static int Opened { get; private set; }
        /// <summary>Checklists completed this round.</summary>
        public static int Completed { get; private set; }
        /// <summary>Checklists that went Overdue this round.</summary>
        public static int Overdue { get; private set; }
        /// <summary>Checklists that gave up (Overdue → Retired) this round.</summary>
        public static int GaveUp { get; private set; }
        /// <summary>The item kind most often stuck this round, in words ("" none).</summary>
        public static string TopStuck { get; private set; } = "";

        /// <summary>The module: its round reset.</summary>
        internal static Module Register() => new Module("收尾")
        {
            Reset = Reset,
        };

        /// <summary>
        /// Once a second (phase 4, after ShipMode.Tick; the lazy chain at the same point): open a checklist per incident that
        /// reached Contained, build the signals, step each run, probe its open items, complete or give up. K2 fills it;
        /// only while &lt;IncidentFixes recovery&gt; is on.
        /// </summary>
        public static void Tick(double now)
        {
        }

        /// <summary>Rest-layer points for a publisher of <paramref name="kind"/>: Weights.RecoveryPoints while a Running/Overdue list has such an item pending, else 0.</summary>
        public static float Points(RecoveryItemKind kind) => 0f;

        /// <summary>An item of (<paramref name="kind"/>, <paramref name="subject"/>) is pending in an open checklist.</summary>
        public static bool Pending(RecoveryItemKind kind, int subject) => false;

        /// <summary>Adds every live checklist (its incident kind, key and state) to <paramref name="into"/>.</summary>
        public static void Of(List<(IncidentKind Kind, int Key, RecoveryState State)> into)
        {
        }

        /// <summary>Adds the items of one incident's checklist to <paramref name="into"/> (none: no such list).</summary>
        public static void ItemsOf(IncidentKind kind, int key, List<ChecklistItem> into)
        {
        }

        /// <summary>The round line "收尾：事故 N，完成 a、逾時放棄 b、進行中 c（最常卡：…）；重開門 r（玩家動過略過 p）" ("" none this round).</summary>
        public static string RoundLine() => "";

        /// <summary>Round start: forgets every checklist and the counts.</summary>
        public static void Reset()
        {
            Opened = 0;
            Completed = 0;
            Overdue = 0;
            GaveUp = 0;
            TopStuck = "";
        }
    }
}
