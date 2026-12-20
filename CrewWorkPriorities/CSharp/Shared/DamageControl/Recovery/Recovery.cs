// contract 2.22.5 C0 (SPEC-2.22.5 §3.2-§3.6, §4.3); K2 bodies. Frozen surface: Build, Probe, PublishJobs, SayDone. Wiring:
// RecoveryBook.Builders (Build per incident kind), Probe and SayDone (App/Wiring.cs), PublishJobs in BoardJobs.Sources
// (App/BoardKinds.cs). Parts: Recovery.Items.cs (the builders and the item probes), Recovery.Doors.cs (the door restore
// jobs), Recovery.Power.cs (the blackout memory and the power report), Recovery.Lines.cs (the merged done line). Recovery
// adds no owner: it raises the existing publishers (RecoveryBook.Points) and the door restore is its only job. The Survey,
// Suits and Extinguishers probes call K4's accessors (Upkeep.Visited/InsertFirst, Investigation.SeenIn,
// DivingGear.WornSince/StowDeadline, Extinguishers.Returns). Its once-a-second work (Tick) runs from App/Wiring.cs
// IncidentsAndShipMode, right after RecoveryBook.Tick, authority only (2.22.10, APPROX A-10.5; it was DoorControl.Update).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>收尾 (2.22.5): the checklists' items per incident kind, their probes, the door-restore jobs and the completion line.</summary>
    internal static partial class Recovery
    {
        /// <summary>Report items are read again at most this often (s); a gate item is read every second.</summary>
        private const double ReportEvery = 10.0;

        /// <summary>The report items' last answers and until when they hold.</summary>
        private static readonly Dictionary<(RecoveryItemKind, int), (double Until, ItemProbe Probe)> reports = new Dictionary<(RecoveryItemKind, int), (double, ItemProbe)>();

        /// <summary>
        /// The items of one incident's checklist (§3.2 table): Breach and Fire by hull, EnemyVessel by sub;
        /// <paramref name="since"/> is the incident's Detected time.
        /// </summary>
        public static void Build(IncidentKind kind, int key, double since, List<ChecklistItem> into)
        {
            if (into == null) { return; }
            switch (kind)
            {
                case IncidentKind.Breach: BuildBreach(key, since, into); break;
                case IncidentKind.Fire: BuildFire(key, since, into); break;
                case IncidentKind.EnemyVessel: BuildVessel(key, since, into); break;
            }
        }

        /// <summary>
        /// One item's status now (Doors, Survey, Suits, Extinguishers, Reload, Armour, Power, Welders, Tanks, Seal, Pumps, Treat,
        /// Salvage, BattleDoors). A report item's answer is kept <see cref="ReportEvery"/> s. A probe that throws is Pending
        /// "查不到" (the checklist goes Overdue honestly instead of stopping the book).
        /// </summary>
        public static ItemProbe Probe(RecoveryItemKind kind, int subject)
        {
            try
            {
                switch (kind)
                {
                    case RecoveryItemKind.Doors: return ProbeDoor(subject);
                    case RecoveryItemKind.Survey: return ProbeSurvey(subject);
                    case RecoveryItemKind.Suits: return ProbeSuits();
                    case RecoveryItemKind.Extinguishers: return ProbeExtinguishers(subject);
                    case RecoveryItemKind.Reload: return ProbeReload();
                    case RecoveryItemKind.Armour: return ProbeArmour();
                }
                double now = Timing.TotalTime;
                if (reports.TryGetValue((kind, subject), out var kept) && now < kept.Until) { return kept.Probe; }
                var probe = ProbeReport(kind, subject);
                if (reports.Count > 64) { reports.Clear(); }
                reports[(kind, subject)] = (now + ReportEvery, probe);
                return probe;
            }
            catch (Exception e)
            {
                ModLog.Error($"收尾 {RecoveryItems.Words(kind)}", e);
                return Wait("查不到");
            }
        }

        /// <summary>Once a second (BoardJobs.Sources, phase 6): the DoorRestore jobs (ErrandSource.DoorRestore, Rest layer).</summary>
        public static void PublishJobs(double now) => PublishDoors(now);

        /// <summary>Says "[what]收尾完成，回到備戰。" by a bot, merged with others completing within 10 s; chatter (calm only, D7). <paramref name="what"/>: the incident's speech key.</summary>
        public static void SayDone(string what) => QueueDone(what, Timing.TotalTime);

        /// <summary>
        /// Once a second (2.22.10, SPEC-2.22.10 §3.11: App/Wiring.IncidentsAndShipMode, phase 4, right after RecoveryBook.Tick, the
        /// authority only; was DoorControl.Update in phase 2, APPROX A-10.5): the blackout memory, the Reload waive's watch, the merged
        /// done line, the survey asks.
        /// </summary>
        internal static void Tick(double now)
        {
            if (!Fixes.IncidentRecovery.On)
            {
                if (spells.Count > 0 || doneQueue.Count > 0 || surveyAsk.Count > 0) { ResetState(); }
                return;
            }
            WatchPower(now);
            WatchReload();
            FlushDone(now);
            AskSurvey(now);
        }

        /// <summary>Round start (DoorControl.Reset): the restores, the lines, the blackouts, the items' memory and the round counts.</summary>
        internal static void Reset()
        {
            ResetState();
            DoorsRestored = 0;
            PlayerSkipped = 0;
            Restores.Clear();
            skipped.Clear();
        }

        /// <summary>Everything kept between seconds is forgotten (the round start, the switch off).</summary>
        private static void ResetState()
        {
            reports.Clear();
            spells.Clear();
            doneQueue.Clear();
            surveyAsk.Clear();
            askNamed.Clear();
            surveyFrom.Clear();
            extSince.Clear();
            suitsSince = double.NaN;
            suitsWant = 0;
            reloadWant = 0;
            reloadIdleSince = double.NaN;
            reloadWaived = -1;
            reloadProbedAt = double.NegativeInfinity;
            mayRestore.Clear();
            published.Clear();
            doorSaid.Clear();
            doorJobs.Clear();
        }

        /// <summary>An item to build.</summary>
        private static ChecklistItem Item(RecoveryItemKind kind, int subject, ItemClass cls, ItemStatus status = ItemStatus.Pending, string why = "") =>
            new ChecklistItem { Kind = kind, Subject = subject, Class = cls, Status = status, Why = why ?? "" };

        /// <summary>Done, with how many of how many.</summary>
        private static ItemProbe Done(int have = 1, int want = 1) => new ItemProbe(ItemStatus.Done, "", have, want);

        /// <summary>Waived, with its reason (<paramref name="transient"/>: a passing one, asked again on a relapse; r3a-2).</summary>
        private static ItemProbe Waive(string why, bool transient = false) => new ItemProbe(ItemStatus.Waived, why, 0, 0, transient);

        /// <summary>Pending, with what it waits for.</summary>
        private static ItemProbe Wait(string why, int have = 0, int want = 0) => new ItemProbe(ItemStatus.Pending, why, have, want);

        /// <summary>A hull by its entity id (null: gone or not a hull).</summary>
        private static Hull HullOf(int id) => id > 0 && id <= ushort.MaxValue ? Entity.FindEntityByID((ushort)id) as Hull : null;
    }
}
