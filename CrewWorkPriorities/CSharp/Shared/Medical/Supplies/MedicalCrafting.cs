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
    /// peace, one batch at a time, through <see cref="Fabrication"/> (fetch the ingredients, start the fabricator).
    /// Missing ingredients are left for the checklist to report and that item waits a while; a busy fabricator or one
    /// called away only waits a minute. Why a batch wasn't made is in the log. Only medics craft medicine. Each item is
    /// made up to its own need (saline 4; with Neurotrauma the blood bank's empty packs and cartridges by the crew), and
    /// never from what the kit needs itself: no blood pack is ever an ingredient (none can be made aboard), and another
    /// kit item only down to its need (Ringer's and bandages take saline).
    /// </summary>
    internal static class MedicalCrafting
    {
        internal static Module Register() => new Module("醫療用品製作") { Tick = (m, c) => Update(), Reset = Reset };

        private const double UpdateInterval = 10.0;
        private const double Timeout = 180.0;
        private const double RetryAfter = 300.0;
        /// <summary>Called away, or the fabricator was busy: tried again after this.</summary>
        private const double ShortRetry = 60.0;
        private const float Priority = 25f;
        /// <summary>After starting a batch, that item isn't looked at again for this long.</summary>
        private const double Settle = 120.0;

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
            var fabs = Fabrication.Fabricators();
            Dictionary<ItemPrefab, int> spare = null;
            foreach (var k in kit)
            {
                if ((skip.TryGetValue(k.Item, out double until) && now < until) || Aboard(k.Item) >= k.Need) { continue; }
                if (TryStart(k, medic, ai, fabs, now, spare ??= Spare(kit))) { return; }
            }
        }

        /// <summary>
        /// How many of an ingredient a batch may use up: none of the blood packs, and of a kit item only what is aboard
        /// beyond its need. Anything else isn't listed (no limit).
        /// </summary>
        internal static Dictionary<ItemPrefab, int> Spare(List<MedicalKnowledge.KitItem> kit)
        {
            var spare = new Dictionary<ItemPrefab, int>();
            foreach (var pack in MedicalKnowledge.BloodPacks)
            {
                if (ItemPrefab.Prefabs.TryGet(pack, out var prefab)) { spare[prefab] = 0; }
            }
            foreach (var k in kit)
            {
                if (!ItemPrefab.Prefabs.TryGet(k.Item, out var prefab) || spare.ContainsKey(prefab)) { continue; }
                spare[prefab] = System.Math.Max(0, MedicalKnowledge.CountAboard(k.Item) - k.Need);
            }
            return spare;
        }

        private static bool TryStart(MedicalKnowledge.KitItem k, Character medic, HumanAIController ai, List<Fabricator> fabs, double now, Dictionary<ItemPrefab, int> spare)
        {
            var prefab = ItemPrefab.Prefabs[k.Item];
            bool busy = false;
            foreach (var recipe in prefab.FabricationRecipes.Values)
            {
                var fab = Fabrication.FabricatorFor(fabs, recipe, medic);
                if (fab == null)
                {
                    string why = Fabrication.WhyNot(fabs, recipe, medic);
                    if (why != null) { lastShort = $"{k.Name}：{why}"; }
                    busy |= why != null && why.StartsWith("製造機");
                    continue;
                }
                var wanted = recipe.RequiredItems.SelectMany(r => r.ItemPrefabs).ToHashSet();
                var missing = Fabrication.Gather(recipe, Fabrication.Pool(medic, wanted, spare), new HashSet<Item>(), out var items);
                if (missing.Count > 0)
                {
                    // An ingredient the kit needs itself (a blood pack, the last saline) is kept, not used up.
                    bool kept = missing.Any(m => m.ItemPrefabs.Any(spare.ContainsKey));
                    lastShort = $"{k.Name} 缺 {string.Join("、", missing.Select(m => m.FirstMatchingPrefab?.Name.Value ?? "?").Distinct().Take(3))}{(kept ? "（船上的要留著用）" : "")}";
                    continue;
                }
                var manager = ai.ObjectiveManager;
                var objective = new AIObjectiveFabricate(medic, manager, fab, recipe, items);
                Managed.Add(manager, objective, new ManagedInfo(GearKind.Craft, k.Name, Priority, Cond.Peace) { Medical = true });
                job = new Job { Bot = medic, Objective = objective, Item = k.Item, Started = now };
                DebugConsole.NewMessage($"[CWP 醫療] {medic.Name} 去 {fab.Item.Name} 做 {k.Name}（船上 {Aboard(k.Item)}/{k.Need}，用來治 {k.For}）", Color.LightBlue);
                Speech.Say(medic, Talk.Chatter, Topic.Medic, $"{k.Name}不夠，我去做一個。", "cwpmedcraft", 120f);
                return true;
            }
            skip[k.Item] = now + (busy ? ShortRetry : RetryAfter);
            return false;
        }

        /// <summary>A free medic aboard: not busy with anything as important, not hurt.</summary>
        private static Character PickMedic() =>
            Character.CharacterList.Where(c => c.IsBot && c.IsMedic && Config.IsManagedBot(c) && WorldState.IsAvailable(c) && Loadout.OnOwnSub(c) &&
                    !Casualty.IsWounded(c) && !MedicalKnowledge.NeedsCare(c) && c.AIController is HumanAIController ai &&
                    (ai.ObjectiveManager.CurrentObjective is not AIObjective current || current is AIObjectiveIdle || current.Priority < Priority))
                .OrderBy(c => c.CurrentHull == null ? 1 : 0).FirstOrDefault();

        /// <summary>Aboard, plus what a fabricator is making right now (the objective is done once it starts).</summary>
        private static int Aboard(Identifier item) => MedicalKnowledge.CountAboard(item) + Fabrication.Making(item);

        private static void Follow(double now)
        {
            if (job == null) { return; }
            var manager = (job.Bot.AIController as HumanAIController)?.ObjectiveManager;
            bool running = manager != null && !job.Objective.IsCompleted && !job.Objective.Abandon && manager.Objectives.Contains(job.Objective);
            if (running && now - job.Started < Timeout && !job.Bot.IsDead) { return; }
            if (running) { job.Objective.Abandon = true; }
            string why = null;
            if (job.Objective.IsCompleted)
            {
                made++;
                // Started, not finished: the item turns up when the fabricator is done; don't start it again before.
                skip[job.Item] = now + Settle;
            }
            else
            {
                failed++;
                why = running ? $"超過 {Timeout:0} 秒" : job.Bot.IsDead || !WorldState.IsAvailable(job.Bot) ? "人倒下了" : job.Objective.Failure ?? "被叫去做更急的事";
                // Called away or timed out: tried again soon; a real failure (an ingredient gone, no fabricator) waits.
                skip[job.Item] = now + (job.Objective.Failure == null ? ShortRetry : RetryAfter);
            }
            DebugConsole.NewMessage($"[CWP 醫療] {job.Bot.Name} {(job.Objective.IsCompleted ? "開始做" : "沒做成")} {ItemPrefab.Prefabs[job.Item].Name.Value}" +
                $"{(why != null ? $"（{why}，{(job.Objective.Failure == null ? ShortRetry : RetryAfter):0} 秒後再試）" : "")}", job.Objective.IsCompleted ? Color.LightGreen : Color.Orange);
            job = null;
        }

        public static string Summary() =>
            !MedicalKnowledge.Settings.Craft ? "醫療用品製作：關閉" :
            $"醫療用品製作：做好 {made}、沒做成 {failed}{(job != null ? $"｜{job.Bot.Name} 正在做 {ItemPrefab.Prefabs[job.Item].Name.Value}" : "")}{(lastShort != null ? $"｜{lastShort}" : "")}";
    }
}
