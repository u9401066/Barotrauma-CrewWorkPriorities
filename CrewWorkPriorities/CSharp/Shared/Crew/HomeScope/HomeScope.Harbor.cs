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

        private static HashSet<Hull> pens => Mine.pens;
        private static ref double pensUntil => ref Mine.pensUntil;

        /// <summary>What the station's dwellers are repairing or working at (2.22.1, SPEC §8.2), as of <see cref="residentsAt"/>.</summary>
        private static HashSet<Item> residentRepairs => Mine.residentRepairs;
        /// <summary>Game seconds of the last look at the dwellers (NegativeInfinity: none this round).</summary>
        private static ref double residentsAt => ref Mine.residentsAt;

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
            double now = GameClock.Now;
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

        /// <summary>2.26.2: a resident of our station, awake and able to talk, whose work is the manager's desk (<see cref="HomeFacts.IsManagerDesk"/>).</summary>
        internal static bool IsManager(Character c)
        {
            if (!IsDweller(c) || c.IsKnockedDown || c.SpeechImpediment >= 100f || c.AIController is not HumanAIController { ObjectiveManager: AIObjectiveManager manager }) { return false; }
            foreach (var order in manager.CurrentOrders)
            {
                if (order?.Objective is AIObjectiveOperateItem { Component.Item: Item desk } && HomeFacts.IsManagerDesk(desk)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// 2.26.2: the voice of our station while it is home: its manager, when nobody talks to him (the content's own conversation
        /// makes him follow whoever does by a forced order). Null: none, he is down or busy, or &lt;HomeFixes household&gt; is off;
        /// then the crew says it.
        /// </summary>
        internal static Character Manager
        {
            get
            {
                if (Station == null || !Fixes.HouseholdList.On || !IsHome(Station)) { return null; }
                foreach (var c in Character.CharacterList)
                {
                    // Two desks: the other manager speaks while this one is talked to.
                    if (IsManager(c) && ((HumanAIController)c.AIController).ObjectiveManager.ForcedOrder == null) { return c; }
                }
                return null;
            }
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
            double now = GameClock.Now;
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
