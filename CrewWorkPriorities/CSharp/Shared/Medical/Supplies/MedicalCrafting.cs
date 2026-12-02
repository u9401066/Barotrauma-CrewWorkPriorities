using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 醫療用品製作 (making the medical kit). The port checklist knows what the installed medical mods need aboard
    /// (<see cref="MedicalKnowledge.Kit"/>); what a fabricator aboard can make from what is aboard, a free medic makes in
    /// peace, one batch at a time, with the same steps as the husk cure (<see cref="Husks"/>: fetch the ingredients, start
    /// the fabricator). Missing ingredients are left for the checklist to report, and that item isn't tried again for a
    /// while. Only medics craft medicine.
    /// </summary>
    internal static class MedicalCrafting
    {
        internal static Module Register() => new Module("醫療用品製作") { Tick = (m, c) => Update(), Reset = Reset };

        private const double UpdateInterval = 10.0;
        private const double Timeout = 180.0;
        private const double RetryAfter = 300.0;
        private const float Priority = 25f;

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveFabricate Objective;
            public Identifier Item;
            public double Started;
        }

        private static Job job;
        private static readonly Dictionary<Identifier, double> skip = new Dictionary<Identifier, double>();
        private static double nextUpdate;
        private static int made, failed;
        private static string lastShort;

        public static void Reset()
        {
            job = null;
            skip.Clear();
            nextUpdate = 0;
            made = failed = 0;
            lastShort = null;
        }

        public static void Update()
        {
            if (!MedicalKnowledge.Settings.Craft || !Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            Follow(now);
            if (job != null || !WorldState.Holds(Cond.Peace) || DamageControl.Active || WorldState.Boarded) { return; }
            var kit = MedicalKnowledge.Kit();
            if (kit.Count == 0) { return; }
            var medic = PickMedic();
            if (medic?.AIController is not HumanAIController ai) { return; }
            var fabs = Husks.Fabricators();
            foreach (var k in kit)
            {
                if ((skip.TryGetValue(k.Item, out double until) && now < until) || Aboard(k.Item) >= MedicalKnowledge.KitCount) { continue; }
                if (TryStart(k, medic, ai, fabs, now)) { return; }
            }
        }

        private static bool TryStart(MedicalKnowledge.KitItem k, Character medic, HumanAIController ai, List<Fabricator> fabs, double now)
        {
            var prefab = ItemPrefab.Prefabs[k.Item];
            foreach (var recipe in prefab.FabricationRecipes.Values)
            {
                var fab = Husks.FabricatorFor(fabs, recipe, medic);
                if (fab == null) { continue; }
                var wanted = recipe.RequiredItems.SelectMany(r => r.ItemPrefabs).ToHashSet();
                var missing = Husks.Gather(recipe, Husks.Pool(medic, wanted), new HashSet<Item>(), out var items);
                if (missing.Count > 0)
                {
                    lastShort = $"{k.Name} 缺 {string.Join("、", missing.Select(m => m.FirstMatchingPrefab?.Name.Value ?? "?").Distinct().Take(3))}";
                    continue;
                }
                var manager = ai.ObjectiveManager;
                var objective = new AIObjectiveFabricate(medic, manager, fab, recipe, items);
                Managed.Add(manager, objective, new ManagedInfo(GearKind.Craft, k.Name, Priority, Cond.Peace) { Medical = true });
                job = new Job { Bot = medic, Objective = objective, Item = k.Item, Started = now };
                DebugConsole.NewMessage($"[CWP 醫療] {medic.Name} 去 {fab.Item.Name} 做 {k.Name}（船上 {Aboard(k.Item)}/{MedicalKnowledge.KitCount}，用來治 {k.For}）", Color.LightBlue);
                Speech.Say(medic, Talk.Chatter, Topic.Medic, $"{k.Name}不夠，我去做一個。", "cwpmedcraft", 120f);
                return true;
            }
            skip[k.Item] = now + RetryAfter;
            return false;
        }

        /// <summary>A free medic aboard: not busy with anything as important, not hurt.</summary>
        private static Character PickMedic() =>
            Character.CharacterList.Where(c => c.IsBot && c.IsMedic && Config.IsManagedBot(c) && WorldState.IsAvailable(c) && Loadout.OnOwnSub(c) &&
                    !Casualty.IsWounded(c) && !MedicalKnowledge.NeedsCare(c) && c.AIController is HumanAIController ai &&
                    (ai.ObjectiveManager.CurrentObjective is not AIObjective current || current is AIObjectiveIdle || current.Priority < Priority))
                .OrderBy(c => c.CurrentHull == null ? 1 : 0).FirstOrDefault();

        private static int Aboard(Identifier item) =>
            Item.ItemList.Count(i => !i.Removed && i.Prefab.Identifier == item && i.ConditionPercentage >= 1f &&
                (WorldState.IsCrewSub(i.Submarine) || (i.GetRootInventoryOwner() is Character owner && owner.IsOnPlayerTeam)));

        private static void Follow(double now)
        {
            if (job == null) { return; }
            var manager = (job.Bot.AIController as HumanAIController)?.ObjectiveManager;
            bool running = manager != null && !job.Objective.IsCompleted && !job.Objective.Abandon && manager.Objectives.Contains(job.Objective);
            if (running && now - job.Started < Timeout && !job.Bot.IsDead) { return; }
            if (running) { job.Objective.Abandon = true; }
            if (job.Objective.IsCompleted) { made++; }
            else
            {
                failed++;
                skip[job.Item] = now + RetryAfter;
            }
            DebugConsole.NewMessage($"[CWP 醫療] {job.Bot.Name} {(job.Objective.IsCompleted ? "做好了" : "沒做成")} {ItemPrefab.Prefabs[job.Item].Name.Value}", job.Objective.IsCompleted ? Color.LightGreen : Color.Orange);
            job = null;
        }

        public static string Summary() =>
            !MedicalKnowledge.Settings.Craft ? "醫療用品製作：關閉" :
            $"醫療用品製作：做好 {made}、沒做成 {failed}{(job != null ? $"｜{job.Bot.Name} 正在做 {ItemPrefab.Prefabs[job.Item].Name.Value}" : "")}{(lastShort != null ? $"｜{lastShort}" : "")}";
    }
}
