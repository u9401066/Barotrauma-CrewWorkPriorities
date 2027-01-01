using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The medic reports actual kit stock. Only routine replenishment waits for the player's decision.</summary>
    internal static partial class MedicalCrafting
    {
        internal static bool AtPort => WorldState.Docked && (WorldState.AtOutpost || WorldState.AtHome);
        internal static bool AskAtPort => Fixes.MedOrders.On && BoardJobs.Wave2 && AtPort;
        internal static bool PortReady => AskAtPort && MedicalKnowledge.Settings.Craft && MayCraft() &&
            job == null && ingredient == null && MedBrief.MissingNow.Count == 0;

        internal static bool RoutineRule(bool patient, bool enabled, bool port, bool deferred) =>
            patient || !enabled || (!port && !deferred);

        private static bool RoutineAllowed(Target t) =>
            RoutineRule(t.Patient, Fixes.MedOrders.On && BoardJobs.Wave2, AtPort, Mine.portWait.Contains(t.Item));

        /// <summary>A declined or unfinished proposal stays out of automatic restocking when leaving this port.</summary>
        internal static void HoldKit(Identifier id) => Mine.portWait.Add(id);

        internal static void NewVisit() => Mine.portWait.Clear();

        internal static bool CanReview(Character c) => c.IsMedic && !Casualty.IsWounded(c) && !MedicalKnowledge.NeedsCare(c) &&
            BoardDuty(c) == Duty.Free && c.AIController is HumanAIController ai && MedicDuty.RescueTarget(ai) == null;

        /// <summary>Count only accessible stock and batches already in progress, using the active mod's kit.</summary>
        internal static List<(Identifier Item, int Have, int Need)> PortKit(List<Fabricator> fabs)
        {
            var kit = MedicalKnowledge.Kit().ToList();
            if (kit.Count == 0) { return BasicKit(fabs); }
            var stock = MedicalKnowledge.StockOf(kit.Select(k => k.Item).ToHashSet());
            return kit.Select(k => (k.Item, stock.GetValueOrDefault(k.Item) + Fabrication.Making(fabs, k.Item), k.Need)).ToList();
        }

        /// <summary>Without a mod kit, count substitutes once but propose only an explicitly requested medicine.</summary>
        private static List<(Identifier Item, int Have, int Need)> BasicKit(List<Fabricator> fabs)
        {
            var rows = new List<(Identifier Item, int Have, int Need)>();
            foreach (var (line, want) in Readiness.PortMedicine())
            {
                var ids = line.Medicine;
                var id = line.Ids.FirstOrDefault(i => MedicalKnowledge.IsMedicine(i) && !ItemBans.Banned(i));
                if (id.IsEmpty || rows.Any(k => k.Item == id)) { continue; }
                int have = MedicalKnowledge.StockOf(ids, line.MinCondition).Values.Sum() + ids.Sum(i => Fabrication.Making(fabs, i));
                rows.Add((id, have, want));
            }
            return rows;
        }

        /// <summary>Use the medical planner's own reserves, urgency and per-round limits. A quote never includes salvage.</summary>
        internal static IEnumerable<(FabricationRecipe Recipe, Dictionary<ItemPrefab, int> Limits, int Have, int Need)>
            PortBatches(Character medic, List<Fabricator> fabs, ItemPrefab only = null)
        {
            if (!CanReview(medic)) { yield break; }
            double now = GameClock.Now;
            var targets = Targets(fabs);
            if (targets.Any(t => t.Patient)) { yield break; }
            if (MedicalKnowledge.Kit().Count == 0)
            {
                foreach (var k in BasicKit(fabs))
                {
                    if (k.Have >= k.Need || targets.Any(t => t.Item == k.Item)) { continue; }
                    targets.Add(new Target { Item = k.Item, Name = Name(k.Item), For = "出航備藥", Have = k.Have, Need = k.Need,
                        Urgency = CraftPlanner.Urgency(k.Need, k.Have, false) });
                }
            }
            if (targets.Count == 0) { yield break; }
            var pass = new Pass(medic, fabs, new List<Deconstructor>(), targets, now);
            foreach (var t in targets)
            {
                if ((only != null && only.Identifier != t.Item) || skip.GetValueOrDefault(t.Item) > now ||
                    !MayStart(started.GetValueOrDefault(t.Item), t.Need, MedicalKnowledge.IsReusable(t.Item))) { continue; }
                var plan = pass.Plan(t);
                if (!plan.Ok || plan.Indirect || plan.Steps.Count != 1 || plan.Steps[0].Item != t.Item) { continue; }
                yield return ((FabricationRecipe)plan.Steps[0].Recipe.Tag, pass.Limits(t), t.Have, t.Need);
            }
        }

        /// <summary>Track a confirmed batch so the medical collector can free its machine and count reusable devices.</summary>
        internal static void PortMade(Fabricator fab, Item item)
        {
            var id = item.Prefab.Identifier;
            started[id] = started.GetValueOrDefault(id) + 1;
            Expect(fab.Item, item.Prefab, false, GameClock.Now + Settle);
        }
    }
}
