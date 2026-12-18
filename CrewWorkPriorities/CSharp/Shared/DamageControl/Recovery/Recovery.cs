// contract 2.22.5 C0 (SPEC-2.22.5 §3.2-§3.6, §4.3). Owner after fan-out: K2 (the bodies, in Recovery.cs, Recovery.Items.cs,
// Recovery.Doors.cs, Recovery.Power.cs, Recovery.Lines.cs). Frozen surface: the four members below. Wiring:
// RecoveryBook.Builders (Build per incident kind), Probe and SayDone (App/Wiring.cs), PublishJobs in BoardJobs.Sources
// (App/BoardKinds.cs). The Survey, Suits and Extinguishers probes call K4's accessors (Upkeep.Visited/InsertFirst,
// Investigation.SeenIn, DivingGear.WornSince/StowDeadline, Extinguishers.Returns), neutral until K4 merges. Recovery adds
// no owner: it raises the existing publishers (RecoveryBook.Points) and the door restore is its only job. C0 body: neutral.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>收尾 (2.22.5): the checklists' items per incident kind, their probes, the door-restore jobs and the completion line.</summary>
    internal static class Recovery
    {
        /// <summary>
        /// The items of one incident's checklist (§3.2 table): Breach and Fire by hull, EnemyVessel by sub;
        /// <paramref name="since"/> is the incident's Detected time. C0: none.
        /// </summary>
        public static void Build(IncidentKind kind, int key, double since, List<ChecklistItem> into)
        {
        }

        /// <summary>One item's status now (Doors, Survey, Suits, Extinguishers, Reload, Armour, Power, Welders, Tanks, Seal, Pumps, Treat, Salvage, BattleDoors). C0: pending, nothing known.</summary>
        public static ItemProbe Probe(RecoveryItemKind kind, int subject) => new ItemProbe(ItemStatus.Pending, "", 0, 0);

        /// <summary>Once a second (BoardJobs.Sources, phase 6): the DoorRestore jobs (ErrandSource.DoorRestore, Rest layer). C0: none.</summary>
        public static void PublishJobs(double now)
        {
        }

        /// <summary>Says "[what]收尾完成，回到備戰。" by a bot, merged with others completing within 10 s; chatter (calm only, D7). C0: silent.</summary>
        public static void SayDone(string what)
        {
        }
    }
}
