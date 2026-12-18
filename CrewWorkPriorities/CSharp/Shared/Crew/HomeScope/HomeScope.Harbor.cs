// 2.22.7 (K4, SPEC-2.22.7 §3.10, H1): the Home & Harbor names moved out of the home code into its adapter
// (Integrations/HomeAndHarbor, declared to HomeFacts); this part only asks HomeFacts. R26: no mod name is left here.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Home &amp; Harbor's machinery, which no chooser touches: its workstations, pens and planters (every resource generator)
    /// fill and empty themselves (the dwellers' own jobs), and a pen keeps its food on the floor. CWP references no Home &amp;
    /// Harbor assembly; since 2.22.7 its adapter declares the component types' names (<see cref="HomeFacts"/>, cached per
    /// prefab there), so without the DLC nothing here is a resident machine; pens are the station's rooms with a pen
    /// generator in them, looked up again every half minute.
    /// </summary>
    internal static partial class HomeScope
    {
        /// <summary>The station's pens are looked up again this often (s).</summary>
        private const double PenInterval = 30.0;

        private static readonly HashSet<Hull> pens = new HashSet<Hull>();
        private static double pensUntil;

        /// <summary>What the station's dwellers are repairing or working at (2.22.1, SPEC §8.2), as of <see cref="residentsAt"/>.</summary>
        private static readonly HashSet<Item> residentRepairs = new HashSet<Item>();
        /// <summary>Game seconds of the last look at the dwellers (NegativeInfinity: none this round).</summary>
        private static double residentsAt = double.NegativeInfinity;

        /// <summary>Round start: the station's pens are looked up again (the prefab kinds don't change), the dwellers' work too.</summary>
        private static void ResetHarbor()
        {
            pens.Clear();
            pensUntil = 0;
            residentRepairs.Clear();
            residentsAt = double.NegativeInfinity;
        }

        /// <summary>
        /// 2.22.1 (SPEC §8.2): a dweller of our station (Home &amp; Harbor's FriendlyNPC residents, never our crew) is on its way
        /// to repair this device, repairing it, or has it selected: the crew's overhaul leaves it to them. Residents repair
        /// on our own outpost because vanilla allows a FriendlyNPC's objectives in a Team1 outpost (AIObjective.IsAllowed).
        /// Looked up at most once a second.
        /// </summary>
        internal static bool ResidentRepairs(Item item)
        {
            var station = Station;
            if (item == null || station == null || item.Submarine != station) { return false; }
            double now = Timing.TotalTime;
            if (now - residentsAt >= 1.0 || now < residentsAt)
            {
                residentsAt = now;
                residentRepairs.Clear();
                foreach (var c in Character.CharacterList)
                {
                    if (c.IsDead || c.Removed || c.OnOurTeam() || c.TeamID != CharacterTeamType.FriendlyNPC || c.Submarine != station) { continue; }
                    if (c.SelectedItem != null) { residentRepairs.Add(c.SelectedItem); }
                    if (c.AIController is HumanAIController ai && ai.ObjectiveManager?.CurrentObjective is AIObjective current) { AddRepairs(current, 0); }
                }
            }
            return residentRepairs.Contains(item);
        }

        /// <summary>The devices an objective and its steps repair (vanilla's AIObjectiveRepairItem), a few levels deep.</summary>
        private static void AddRepairs(AIObjective objective, int depth)
        {
            if (objective is AIObjectiveRepairItem repair && repair.Item != null) { residentRepairs.Add(repair.Item); }
            if (depth >= 4) { return; }
            foreach (var step in objective.SubObjectives) { AddRepairs(step, depth + 1); }
        }

        /// <summary>A Home &amp; Harbor workstation, pen or planter (or a container inside one): never a place to store into or take from.</summary>
        internal static bool IsHarborMachine(Item item)
        {
            var root = item?.RootContainer ?? item;
            return root != null && (HomeFacts.IsResidentMachine(item) || HomeFacts.IsResidentMachine(root));
        }

        /// <summary>A room of our station with a pen in it: what lies there is the creatures' food, not tidying.</summary>
        internal static bool IsPen(Hull hull)
        {
            var station = Station;
            if (hull == null || station == null || hull.Submarine != station || HomeFacts.PenTypeCount == 0) { return false; }
            double now = Timing.TotalTime;
            if (now >= pensUntil)
            {
                pensUntil = now + PenInterval;
                pens.Clear();
                foreach (var item in Item.ItemList)
                {
                    if (!item.Removed && item.Submarine == station && item.CurrentHull != null && HomeFacts.IsPen(item)) { pens.Add(item.CurrentHull); }
                }
            }
            return pens.Contains(hull);
        }
    }
}
