using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Cures: counted, crafted, fetched.</summary>
    internal static partial class Husks
    {
        /// <summary>Scratch: the items <see cref="Count"/> looks at (emptied after it).</summary>
        private static readonly List<Item> countScratch = new List<Item>();
        /// <summary>The cures' prefabs (<see cref="IsCure"/>; 2.26.0: before, every item in the world was asked).</summary>
        private static readonly ItemScan.PrefabFilter cureItems = new ItemScan.PrefabFilter(p => AllCures.Any(c => c.Identifier == p.Identifier), noBanned: true, Array.Empty<Identifier>());

        /// <summary>The cures and the antibiotics aboard or on our crew now.</summary>
        private static void Count()
        {
            cureAboard = cureReachable = antibiotics = 0;
            cureWaiting = false;
            ItemScan.CandidatesNow(HuskMeds.Antibiotics, countScratch);
            foreach (var item in countScratch)
            {
                if (HuskMeds.IsAntibiotic(item) && !IsCure(item.Prefab) && OnOurSide(item, out _)) { antibiotics++; }
            }
            ItemScan.CandidatesNow(cureItems, countScratch);
            foreach (var item in countScratch)
            {
                if (item.Condition <= 0f || !IsCure(item.Prefab) || !OnOurSide(item, out var holder)) { continue; }
                cureAboard++;
                // Vanilla never takes from a fabricator ("don't take" tag); a finished one is collected first.
                if (holder == null ? !Fabrication.InFabricator(item) : holder.IsBot) { cureReachable++; }
                // 2.22.7 recheck 3 (r3b-1): Collect's candidate (any bot): a finished one waits in one of our fabricators.
                else if (holder == null && item.ParentInventory?.Locked == false && Fabrication.Ours(item)) { cureWaiting = true; }
            }
            countScratch.Clear();
        }

        /// <summary>Ours to use (no stolen goods, nothing in a cabinet the players keep: a cure nobody may take is none), and with one of our living crew (<paramref name="holder"/>) or on a crew sub.</summary>
        private static bool OnOurSide(Item item, out Character holder)
        {
            var root = item.GetRootInventoryOwner();
            holder = root as Character;
            return !HomeScope.NotOurs(item) && (holder != null ? !holder.IsDead && holder.OnOurTeam() : WorldState.IsCrewSub(item.Submarine ?? root?.Submarine));
        }

        private static string PlanText(Plan plan)
        {
            if (plan.Fabricator == null) { return plan.Busy != null ? $"現在不能合成：{plan.Busy}。" : "船上沒有能合成它的製造機。"; }
            if (plan.Step == null) { return $"合成還缺：{string.Join("、", plan.Missing)}。"; }
            string target = plan.Step.Recipe.TargetItem.Name.Value;
            return plan.Intermediate
                ? $"可以先在{plan.Step.Fab.Item.Name}做{target}，再合成 {CureName}。"
                : $"材料齊全，可以在{plan.Step.Fab.Item.Name}合成。";
        }

        /// <summary>Best medic bot available (the acting medic when there is none).</summary>
        private static Character Crafter()
        {
            Character best = null;
            // 2.21: through the roster (the medics on the list are available; the acting medic is asked here).
            var need = new FreeNeed(WorkKind.Errand, WorkClass.Support, float.NaN, null, FreeFlags.MainSub | FreeFlags.AllowOrdered, FreeClaims.None);
            foreach (var c in WorldState.AvailableMedics)
            {
                if (!Config.IsManagedBot(c) || !RosterSweep.Free(c, need, "Husks.Crafter")) { continue; }
                if (best == null || c.GetSkillLevel(Tags.MedicalSkill) > best.GetSkillLevel(Tags.MedicalSkill)) { best = c; }
            }
            if (best != null) { return best; }
            var acting = WorldState.ActingMedic;
            return Config.IsManagedBot(acting) && RosterSweep.Free(acting, need, "Husks.Crafter") ? acting : null;
        }

        private static void Craft(double now)
        {
            if (!Settings.Craft) { return; }
            SettleJob(now);
            WatchRunning(now);
            SettleFetch(now);
            cureDue = false;
            if (job != null || running != null || fetch != null || now < nextCraft) { return; }
            bool threat = now - lastThreat < ThreatMemory;
            if (!threat && needsCure.Count == 0) { return; }
            // 2.22.7 (K4, jobswave2): on the board the crafting is offered (Husks.CureJobs.cs) and the board picks the medic.
            if (ChoreBoard.On)
            {
                // 2.22.7 recheck 3 (r3b-1): offered only when a grant would have something to do (CraftFor's own tests): a
                // finished cure to collect, or fewer aboard than wanted (2.22.6 stopped here quietly), so no grant-release loop.
                cureDue = cureWaiting || cureAboard < Math.Max(needsCure.Count, Settings.Stock);
                return;
            }
            // 2.22.9 recheck 2 (r2a-2): the old pick only with jobswave2 itself off (board off or isolated: vanilla).
            if (!ChoreBoard.OldPick) { return; }
            ChoreBoard.Ran(CraftFor(Crafter(), now, null));
        }

        /// <summary>
        /// The crafter's part: collect a finished cure, or make the cure (or the missing ingredient one recipe down) while
        /// fewer than wanted are aboard; nothing can be made: said, and looked at again in 30 s. <paramref name="lease"/>: the
        /// board's grant (2.22.7; the lease is the claim); null: the old pick, claimed as an errand. True: something started.
        /// </summary>
        private static bool CraftFor(Character crafter, double now, BoardLease lease)
        {
            int want = Math.Max(needsCure.Count, Settings.Stock);
            if (crafter?.AIController is not HumanAIController ai) { return false; }
            var manager = ai.ObjectiveManager;
            float priority = CurePriority;
            if (BusierThanCure(manager)) { return false; }
            if (Collect(crafter, manager, priority))
            {
                fetch.Lease = lease;
                return true;
            }
            if (cureAboard >= want) { return false; }
            var plan = MakePlan(crafter);
            if (plan.Step == null)
            {
                nextCraft = now + 30.0;
                if (now - lastMissing >= MissingRepeat)
                {
                    lastMissing = now;
                    string text = $"沒辦法合成 {CureName}：" + PlanText(plan);
                    Log.Line($"[CWP] {crafter.Name}：{text}", Color.Orange);
                    if (needsCure.Count > 0 && Settings.Announce) { Say(crafter, Talk.Help, text, "cwpcuremissing", 60f); }
                }
                return false;
            }
            Executor.Trips.Prune(manager, below: priority);
            var step = plan.Step;
            string target = step.Recipe.TargetItem.Name.Value;
            var objective = new AIObjectiveFabricate(crafter, manager, step.Fab, step.Recipe, step.Items);
            // 2.22.7 review (jobs-1): refused by the trip table (another job's objective of the type kept): nothing starts.
            if (!Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Craft, target, priority, Cond.None) { Medical = true })) { return false; }
            var started = new Job { Bot = crafter, Manager = manager, Objective = objective, Lease = lease };
            job = started;
            if (lease == null)
            {
                // R36 kept jobswave2 2.22.10
                RosterSweep.Claim(crafter, ErrandSource.HuskCure, crafter.ID, $"合成@{target}", "Husks", WorkClass.Support, step.Fab.Item.CurrentHull, objective,
                    held: () => job == started, lapse: () => started.Lapsed = true);
            }
            string reason = needsCure.Count > 0 ? $"{needsCure.Count} 人感染" : $"備用庫存 {cureAboard}/{Settings.Stock}";
            Log.Line(
                $"[CWP] {crafter.Name}：去{step.Fab.Item.Name}合成 {target}（{reason}，材料：{string.Join("、", step.Items.Select(i => i.Name))}，優先 {priority:0.#}）{(lease != null ? "（工作板）" : "")}",
                Color.LightGreen);
            return true;
        }

        private static void SettleJob(double now)
        {
            if (job == null) { return; }
            var o = job.Objective;
            bool alive = !job.Bot.Removed && !job.Bot.IsDead;
            if (alive && !o.Started && !o.Abandon && job.Manager.Objectives.Contains(o) && !job.Lapsed) { return; }
            // 2.21: a lapsed lease takes the job off the crafter (as an interruption; it is planned again after the short wait).
            if (job.Lapsed && !o.Started) { Executor.Trips.Drop(job.Manager, o, TripEnd.Preempted, "合成解藥：一直在做別的，租約逾時"); }
            if (o.Started)
            {
                running = new Running { Fab = o.Fabricator, Recipe = o.Recipe, Bot = job.Bot, Since = now };
                string target = o.Recipe.TargetItem.Name.Value;
                float seconds = o.Fabricator.GetRequiredTime(o.Recipe, job.Bot);
                Log.Line($"[CWP] {job.Bot.Name}：開始在{o.Fabricator.Item.Name}合成 {target}（約 {seconds:0} 秒）", Color.LightGreen);
                if (Settings.Announce && IsCure(o.Recipe.TargetItem))
                {
                    Say(job.Bot, Talk.Report, $"開始在{o.Fabricator.Item.Name}合成 {CureName}，大約 {seconds:0} 秒。", "cwpcurestart", 30f);
                }
            }
            else
            {
                nextCraft = now + (o.Failure == null ? ShortRetry : CraftRetry);
                Log.Line($"[CWP] {job.Bot.Name}：合成 {o.Recipe.TargetItem.Name.Value} 沒完成（{o.Failure ?? (job.Lapsed ? "一直在做別的，租約逾時" : "被更重要的事打斷")}）", Color.Orange);
            }
            var lease = job.Lease;
            job.Lease = null;
            job = null;
            CureLetGo(lease, "合成解藥結束");
        }

        private static void WatchRunning(double now)
        {
            if (running == null) { return; }
            var fab = running.Fab;
            if (!fab.Item.Removed && fab.fabricatedItem == running.Recipe && now - running.Since < RunningLimit) { return; }
            var target = running.Recipe.TargetItem;
            bool made = !fab.Item.Removed && fab.OutputContainer?.Inventory.AllItems.Any(i => i.Prefab == target) == true;
            if (made)
            {
                Log.Line($"[CWP] {fab.Item.Name} 合成完成：{target.Name.Value}", Color.LightGreen);
                if (Settings.Announce && IsCure(target))
                {
                    var speaker = Speaks(running.Bot) ? running.Bot : Reporter(null);
                    Say(speaker, Talk.Report, $"{CureName} 合成好了，在{fab.Item.Name}。", "cwpcuredone", 30f);
                }
            }
            else
            {
                Log.Line($"[CWP] {fab.Item.Name} 合成 {target.Name.Value} 中斷", Color.Orange);
                nextCraft = now + ShortRetry;
            }
            running = null;
        }

        /// <summary>A finished cure waiting in a fabricator: the crafter takes it so vanilla treatment can use it.</summary>
        private static bool Collect(Character bot, AIObjectiveManager manager, float priority)
        {
            var item = Item.ItemList.FirstOrDefault(i =>
                !i.Removed && IsCure(i.Prefab) && i.Condition > 0f && Fabrication.InFabricator(i) && i.ParentInventory?.Locked == false &&
                Fabrication.Ours(i) && !bot.IsItemTakenBySomeoneElse(i));
            if (item == null) { return false; }
            Executor.Trips.Prune(manager, below: priority);
            var objective = new AIObjectiveGetItem(bot, item, manager, equip: false)
            {
                MustBeSpecificItem = true,
                AllowStealing = false,
                SpeakIfFails = false
            };
            // 2.22.7 review (jobs-1): refused by the trip table: no fetch.
            if (!Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Craft, $"取出{item.Name}", priority, Cond.None) { Medical = true })) { return false; }
            fetch = new Fetch { Bot = bot, Manager = manager, Objective = objective, Item = item };
            Log.Line($"[CWP] {bot.Name}：去{item.Container.Name}取出 {item.Name}", Color.LightGreen);
            return true;
        }

        private static void SettleFetch(double now)
        {
            if (fetch == null) { return; }
            var o = fetch.Objective;
            bool alive = !fetch.Bot.Removed && !fetch.Bot.IsDead;
            if (alive && !o.IsCompleted && !o.Abandon && fetch.Manager.Objectives.Contains(o)) { return; }
            if (!fetch.Item.Removed && fetch.Item.GetRootInventoryOwner() == fetch.Bot)
            {
                Log.Line($"[CWP] {fetch.Bot.Name}：{fetch.Item.Name} 帶在身上了", Color.LightGreen);
            }
            else
            {
                nextCraft = now + ShortRetry;
                Log.Line($"[CWP] {fetch.Bot.Name}：沒拿到 {fetch.Item.Name}", Color.Orange);
            }
            var lease = fetch.Lease;
            fetch.Lease = null;
            fetch = null;
            CureLetGo(lease, "取出解藥結束");
        }

        private static HashSet<ItemPrefab> Relevant()
        {
            var cureList = Cures;
            if (relevant != null) { return relevant; }
            relevant = new HashSet<ItemPrefab>();
            foreach (var recipe in cureList.SelectMany(c => c.FabricationRecipes.Values))
            {
                foreach (var req in recipe.RequiredItems)
                {
                    foreach (var prefab in req.ItemPrefabs)
                    {
                        relevant.Add(prefab);
                        foreach (var sub in prefab.FabricationRecipes.Values)
                        {
                            foreach (var subReq in sub.RequiredItems) { relevant.UnionWith(subReq.ItemPrefabs); }
                        }
                    }
                }
            }
            return relevant;
        }

        /// <summary>Ingredients the bot may use for the cure (<see cref="Fabrication.Pool"/>).</summary>
        private static List<Item> Pool(Character bot) => Fabrication.Pool(bot, Relevant());

        /// <summary>The cure if everything is aboard, otherwise a missing ingredient one recipe down; else what's missing.</summary>
        private static Plan MakePlan(Character bot)
        {
            var plan = new Plan();
            if (bot == null || Cures.Count == 0) { return plan; }
            var fabs = Fabrication.Fabricators();
            var pool = Pool(bot);
            foreach (var recipe in Cures.SelectMany(c => c.FabricationRecipes.Values))
            {
                var fab = Fabrication.FabricatorFor(fabs, recipe, bot, urgent: true);
                if (fab == null)
                {
                    plan.Busy ??= Fabrication.WhyNot(fabs, recipe, bot);
                    continue;
                }
                plan.Fabricator ??= fab.Item.Name;
                var reserved = new HashSet<Item>();
                var missing = Fabrication.Gather(recipe, pool, reserved, out var items);
                if (missing.Count == 0)
                {
                    plan.Step = new Step { Fab = fab, Recipe = recipe, Items = items };
                    plan.Intermediate = false;
                    return plan;
                }
                Step first = null;
                var still = new List<string>();
                foreach (var req in missing)
                {
                    Step sub = null;
                    List<string> subMissing = null;
                    foreach (var prefab in req.ItemPrefabs)
                    {
                        foreach (var subRecipe in prefab.FabricationRecipes.Values)
                        {
                            var subFab = Fabrication.FabricatorFor(fabs, subRecipe, bot, urgent: true);
                            if (subFab == null) { continue; }
                            var m = Fabrication.Gather(subRecipe, pool, reserved, out var subItems);
                            if (m.Count == 0)
                            {
                                sub = new Step { Fab = subFab, Recipe = subRecipe, Items = subItems };
                                break;
                            }
                            subMissing ??= m.Select(Describe).ToList();
                        }
                        if (sub != null) { break; }
                    }
                    if (sub != null) { first ??= sub; }
                    else { still.Add(subMissing == null ? Describe(req) : $"{Describe(req)}（可合成，缺 {string.Join("+", subMissing)}）"); }
                }
                if (still.Count == 0 && first != null && plan.Step == null)
                {
                    plan.Step = first;
                    plan.Intermediate = true;
                }
                if (plan.Missing.Count == 0 || (still.Count > 0 && still.Count < plan.Missing.Count)) { plan.Missing = still; }
            }
            return plan;
        }

        /// <summary>Ingredient name, plus who has one the bots can't take (a player, a husk corpse).</summary>
        private static string Describe(FabricationRecipe.RequiredItem req)
        {
            string name = req.FirstMatchingPrefab?.Name.Value ?? req.ItemPrefabs.FirstOrDefault()?.Name.Value ?? "?";
            if (req.Amount > 1) { name += $"×{req.Amount}"; }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.Inventory == null) { continue; }
                bool player = c.OnOurTeam() && !c.IsBot && !c.IsDead;
                bool corpse = c.IsDead && IsHusk(c);
                if (!player && !corpse) { continue; }
                if (c.Inventory.FindAllItems(i => req.MatchesItem(i), recursive: true).Count == 0) { continue; }
                return player ? $"{name}（{c.Name}身上有）" : $"{name}（{c.DisplayName}屍體上有）";
            }
            return name;
        }
    }
}
