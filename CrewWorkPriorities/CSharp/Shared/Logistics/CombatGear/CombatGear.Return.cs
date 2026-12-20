// 2.21.3 (moved out of CombatGear.Restore.cs in 2.22.7 K3, the file limit): RETURNING, the armour carried home from wherever the
// change back left it. 2.22.7 (§3.7): its trip waits for the board's grant as the fetch and the change back do.
using Barotrauma;
using Barotrauma.Items.Components;
using System;

namespace CrewWorkPriorities
{
    /// <summary>2.21.3: the return trip of the change back (RETURNING).</summary>
    internal static partial class CombatGear
    {
        /// <summary>RETURNING: the armour is carried home from where it ended (the floor, the backpack); nowhere to go: left for tidying.</summary>
        private static void StartReturn(GearRecord r, double now)
        {
            var bot = r.Bot;
            var armour = r.Armour;
            var manager = ManagerOf(bot);
            if (armour == null || armour.Removed || armour.GetRootInventoryOwner() is Character other && other != bot)
            {
                Note(r, "護甲被拿走／不見了：紀錄結束", now);
                End(r, GearState.Dropped, now);
                return;
            }
            var home = HomeOf(r);
            if (home == null || manager == null)
            {
                Note(r, $"{armour.Name} 沒有櫃子可放（{Storage.HomeReason(armour)}）→ 先放著，之後收納再收", now);
                Finish(r, now, returned: false);
                return;
            }
            var objective = new AIObjectiveContainItem(bot, armour, home, manager) { RemoveEmpty = false, AllowToFindDivingGear = false };
            var info = new TripInfo(Kind, $"戰備：{armour.Name}→{home.Item.Name}", Armory.Settings.ReturnPriority, Cond.NotBoarded);
            Func<bool> held = () => records.TryGetValue((bot, r.Slot), out var live) && live == r && r.State == GearState.Returning && r.Return == objective;
            void Began(double at)
            {
                r.Return = objective;
                r.Home = home;
                CarryLedger.Claim(bot, armour, "戰備換裝", "換下的護甲送回櫃子", held);
                Enter(r, GearState.Returning, at);
                Note(r, $"把 {armour.Name} 送回 {home.Item.Name}", at);
            }
            // 2.22.7 (K3, §3.7): the board decides when (a pinned job).
            if (Await(r, new PendingTrip { Objective = objective, Info = info, Label = info.Label, Class = WorkClass.Upkeep, Site = home.Item.CurrentHull, Then = Began }, now))
            {
                if (r.Pending != null) { r.Waiting = "等工作板排上"; }
                return;
            }
            Executor.Trips.Add(manager, objective, info);
            // Scenario gaps (SPEC 3 Interplay "Board"): the return trip holds an errand lease like the fetch and the change back.
            // R34 legacy jobswave2: the 2.22.6 errand claim (jobswave2 off and K2's adapter not run). // R36 kept jobswave2 2.22.10
            RosterSweep.Claim(bot, Source, armour.ID, $"戰備：{armour.Name}送回{home.Item.Name}", "戰備換裝", WorkClass.Upkeep, home.Item.CurrentHull, objective, held, lapse: () => { });
            Began(now);
        }

        /// <summary>RETURNING's second: a trigger abandons it (the armour stays at hand), its end finishes the record either way.</summary>
        private static void StepReturning(GearRecord r, double now)
        {
            var manager = ManagerOf(r.Bot);
            if (Triggered)
            {
                // Review fix 1: not a change back (no "fight's over" line as the next fight starts, no count, no flap stamp).
                Count("送回途中又開戰");
                Note(r, "又開戰：護甲先放身邊，紀錄結束（不算換回）", now);
                End(r, GearState.Idle, now);
                return;
            }
            if (r.Return != null && manager != null && manager.Objectives.Contains(r.Return)) { return; }
            r.Return = null;
            bool home = ArmourHome(r);
            if (!home) { Note(r, $"{r.Armour?.Name} 沒送回去 → 先放著，之後收納再收", now); }
            Finish(r, now, returned: home);
        }
    }
}
