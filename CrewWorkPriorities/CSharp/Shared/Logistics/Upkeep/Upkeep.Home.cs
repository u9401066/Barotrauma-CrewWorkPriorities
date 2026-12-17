namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.1 (母港自主): the home upkeep's part in the home loop. Read-only counters for the home backlog (the overhauls
    /// left, the restock's carries left) and the docked summary (overhauls finished), what the sub keeps of a spare before
    /// the station gets any (the restock's rule, for Harbor's Spares jobs), and the hand-over of the station's restock to
    /// those jobs while &lt;HomeFixes stationstock&gt; and the home loop are on.
    /// </summary>
    internal static partial class Upkeep
    {
        /// <summary>Overhaul targets the last scan found (0 when not docked, off, or home isn't quiet).</summary>
        private static int overhaulTargets;
        /// <summary>Kinds of station spare a restock carry may start for (the last restock step).</summary>
        private static int restockShort;

        /// <summary>Round start: the counters, and the backlog's sources (idempotent: the same names replace).</summary>
        private static void ResetHome()
        {
            overhaulTargets = 0;
            restockShort = 0;
            HomeBacklog.Register("整修", () => OverhaulLeft);
            HomeBacklog.Register("哨站補貨", () => RestockLeft);
        }

        /// <summary>The home backlog: devices below the overhaul line someone could start on, plus the overhauls under way.</summary>
        internal static int OverhaulLeft => overhaulTargets + overhauls.Count;

        /// <summary>
        /// The home backlog: the restock's carries left (the one under way, and each kind short that a carry may start for);
        /// 0 while the Spares jobs have taken the restock over (<see cref="RestockYields"/>).
        /// </summary>
        internal static int RestockLeft => RestockYields || !Settings.Enabled || !Settings.Restock ? 0 : (trip != null ? 1 : 0) + restockShort;

        /// <summary>Overhauls finished this round (the docked summary counts the stay's from its mark at docking).</summary>
        internal static int Overhauled => overhauled;

        /// <summary>
        /// 2.22.1: the station's restock (one item a trip, one trip crew-wide) yields to Harbor's Spares jobs: with
        /// &lt;HomeFixes stationstock&gt; and the home loop (&lt;HomeFixes loop&gt;) both on, and the board taking Restock jobs
        /// (not off, not shadowed by cwp_board or by strikes). Any of them not: 2.22.0's restock.
        /// </summary>
        internal static bool RestockYields => Fixes.StationStock.On && Fixes.DockedLoop.On && WorkBoard.IsOn(WorkKind.Restock);

        /// <summary>What the sub keeps of this spare's kind before the station gets any: its readiness list, plus the medic's share of a medical ingredient.</summary>
        internal static int SubKeepOf(Barotrauma.Item sample) =>
            sample == null ? 0 : SubKeep(Readiness.SubKeeps(sample), MedicalIngredient(sample.Prefab), Settings.MedKeep);
    }
}
