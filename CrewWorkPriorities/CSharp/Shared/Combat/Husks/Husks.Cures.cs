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
        private static void Count()
        {
            cureAboard = cureReachable = antibiotics = 0;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.Condition <= 0f || item.Illegitimate) { continue; }
                bool cure = IsCure(item.Prefab);
                if (!cure && !HuskMeds.IsAntibiotic(item)) { continue; }
                var root = item.GetRootInventoryOwner();
                var holder = root as Character;
                if (holder != null ? holder.IsDead || !holder.IsOnPlayerTeam : !WorldState.IsCrewSub(item.Submarine ?? root?.Submarine)) { continue; }
                if (!cure) { antibiotics++; continue; }
                cureAboard++;
                // Vanilla never takes from a fabricator ("don't take" tag); a finished one is collected first.
                if (holder == null ? !InFabricator(item) : holder.IsBot) { cureReachable++; }
            }
        }

        private static string PlanText(Plan plan)
        {
            if (plan.Fabricator == null) { return "船上沒有能合成它的製造機。"; }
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
            foreach (var c in WorldState.AvailableMedics)
            {
                if (!Config.IsManagedBot(c)) { continue; }
                if (best == null || c.GetSkillLevel(Tags.MedicalSkill) > best.GetSkillLevel(Tags.MedicalSkill)) { best = c; }
            }
            if (best != null) { return best; }
            var acting = WorldState.ActingMedic;
            return Config.IsManagedBot(acting) && WorldState.IsAvailable(acting) ? acting : null;
        }

        private static void Craft(double now)
        {
            if (!Settings.Craft) { return; }
            SettleJob(now);
            WatchRunning(now);
            SettleFetch(now);
            if (job != null || running != null || fetch != null || now < nextCraft) { return; }
            bool threat = now - lastThreat < ThreatMemory;
            if (!threat && needsCure.Count == 0) { return; }
            int want = Math.Max(needsCure.Count, Settings.Stock);
            var crafter = Crafter();
            if (crafter?.AIController is not HumanAIController ai) { return; }
            var manager = ai.ObjectiveManager;
            float priority = needsCure.Count > 0 ? Managed.MedicalTripPriority : Settings.StockPriority;
            if (Managed.Active(manager, out var busy) != null && Managed.PriorityFor(busy) >= priority) { return; }
            if (Collect(crafter, manager, priority)) { return; }
            if (cureAboard >= want) { return; }
            var plan = MakePlan(crafter);
            if (plan.Step == null)
            {
                nextCraft = now + 30.0;
                if (now - lastMissing >= MissingRepeat)
                {
                    lastMissing = now;
                    string text = $"沒辦法合成 {CureName}：" + PlanText(plan);
                    DebugConsole.NewMessage($"[CWP] {crafter.Name}：{text}", Color.Orange);
                    if (needsCure.Count > 0 && Settings.Announce) { Say(crafter, Talk.Help, text, "cwpcuremissing", 60f); }
                }
                return;
            }
            Managed.Prune(manager, below: priority);
            var step = plan.Step;
            string target = step.Recipe.TargetItem.Name.Value;
            var objective = new AIObjectiveFabricate(crafter, manager, step.Fab, step.Recipe, step.Items);
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Craft, target, priority, Cond.None) { Medical = true });
            job = new Job { Bot = crafter, Manager = manager, Objective = objective };
            string reason = needsCure.Count > 0 ? $"{needsCure.Count} 人感染" : $"備用庫存 {cureAboard}/{Settings.Stock}";
            DebugConsole.NewMessage(
                $"[CWP] {crafter.Name}：去{step.Fab.Item.Name}合成 {target}（{reason}，材料：{string.Join("、", step.Items.Select(i => i.Name))}，優先 {priority:0.#}）",
                Color.LightGreen);
        }

        private static void SettleJob(double now)
        {
            if (job == null) { return; }
            var o = job.Objective;
            bool alive = !job.Bot.Removed && !job.Bot.IsDead;
            if (alive && !o.Started && !o.Abandon && job.Manager.Objectives.Contains(o)) { return; }
            if (o.Started)
            {
                running = new Running { Fab = o.Fabricator, Recipe = o.Recipe, Bot = job.Bot, Since = now };
                string target = o.Recipe.TargetItem.Name.Value;
                float seconds = o.Fabricator.GetRequiredTime(o.Recipe, job.Bot);
                DebugConsole.NewMessage($"[CWP] {job.Bot.Name}：開始在{o.Fabricator.Item.Name}合成 {target}（約 {seconds:0} 秒）", Color.LightGreen);
                if (Settings.Announce && IsCure(o.Recipe.TargetItem))
                {
                    Say(job.Bot, Talk.Report, $"開始在{o.Fabricator.Item.Name}合成 {CureName}，大約 {seconds:0} 秒。", "cwpcurestart", 30f);
                }
            }
            else
            {
                nextCraft = now + (o.Failure == null ? ShortRetry : CraftRetry);
                DebugConsole.NewMessage($"[CWP] {job.Bot.Name}：合成 {o.Recipe.TargetItem.Name.Value} 沒完成（{o.Failure ?? "被更重要的事打斷"}）", Color.Orange);
            }
            job = null;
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
                DebugConsole.NewMessage($"[CWP] {fab.Item.Name} 合成完成：{target.Name.Value}", Color.LightGreen);
                if (Settings.Announce && IsCure(target))
                {
                    var speaker = Speaks(running.Bot) ? running.Bot : Reporter(null);
                    Say(speaker, Talk.Report, $"{CureName} 合成好了，在{fab.Item.Name}。", "cwpcuredone", 30f);
                }
            }
            else
            {
                DebugConsole.NewMessage($"[CWP] {fab.Item.Name} 合成 {target.Name.Value} 中斷", Color.Orange);
                nextCraft = now + ShortRetry;
            }
            running = null;
        }

        internal static bool InFabricator(Item item) => item.Container?.GetComponent<Fabricator>() != null;

        /// <summary>A finished cure waiting in a fabricator: the crafter takes it so vanilla treatment can use it.</summary>
        private static bool Collect(Character bot, AIObjectiveManager manager, float priority)
        {
            var item = Item.ItemList.FirstOrDefault(i =>
                !i.Removed && IsCure(i.Prefab) && i.Condition > 0f && InFabricator(i) && i.ParentInventory?.Locked == false &&
                WorldState.IsCrewSub(i.Submarine) && !bot.IsItemTakenBySomeoneElse(i));
            if (item == null) { return false; }
            Managed.Prune(manager, below: priority);
            var objective = new AIObjectiveGetItem(bot, item, manager, equip: false)
            {
                MustBeSpecificItem = true,
                AllowStealing = false,
                SpeakIfFails = false
            };
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Craft, $"取出{item.Name}", priority, Cond.None) { Medical = true });
            fetch = new Fetch { Bot = bot, Manager = manager, Objective = objective, Item = item };
            DebugConsole.NewMessage($"[CWP] {bot.Name}：去{item.Container.Name}取出 {item.Name}", Color.LightGreen);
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
                DebugConsole.NewMessage($"[CWP] {fetch.Bot.Name}：{fetch.Item.Name} 帶在身上了", Color.LightGreen);
            }
            else
            {
                nextCraft = now + ShortRetry;
                DebugConsole.NewMessage($"[CWP] {fetch.Bot.Name}：沒拿到 {fetch.Item.Name}", Color.Orange);
            }
            fetch = null;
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

        internal static List<Fabricator> Fabricators()
        {
            var list = new List<Fabricator>();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.Condition <= 0f || !WorldState.IsCrewSub(item.Submarine)) { continue; }
                if (item.GetComponent<Fabricator>() is Fabricator fab && fab.InputContainer != null && fab.OutputContainer != null) { list.Add(fab); }
            }
            return list;
        }

        internal static Fabricator FabricatorFor(List<Fabricator> fabs, FabricationRecipe recipe, Character bot)
        {
            if (recipe.RequiredMoney > 0 || recipe.HideForNonTraitors) { return null; }
            return fabs
                .Where(f => f.fabricationRecipes.ContainsKey(recipe.RecipeHash) && !f.MissingRequiredRecipe(recipe, bot) && f.Item.IsInteractable(bot) &&
                    !(f.fabricationLimits.TryGetValue(recipe.RecipeHash, out int left) && left <= 0))
                .OrderBy(f => f.fabricatedItem != null ? 1 : 0)
                .ThenBy(f => Vector2.DistanceSquared(f.Item.WorldPosition, bot.WorldPosition))
                .FirstOrDefault();
        }

        /// <summary>Ingredients the bot may use: its own, or loose/stored on our sub and not locked away. Own and nearest first.</summary>
        private static List<Item> Pool(Character bot) => Pool(bot, Relevant());

        internal static List<Item> Pool(Character bot, HashSet<ItemPrefab> wanted)
        {
            var list = new List<Item>();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !wanted.Contains(item.Prefab) || item.ParentInventory?.Locked == true) { continue; }
                if (item.GetRootInventoryOwner() != bot)
                {
                    if (!Loadout.IsRestockSource(item, bot) || Armory.IsLocked(item, bot) || NoTake(item)) { continue; }
                    var root = item.GetRootInventoryOwner();
                    if (!WorldState.IsCrewSub(item.Submarine ?? root?.Submarine)) { continue; }
                }
                list.Add(item);
            }
            return list
                .OrderBy(i => i.GetRootInventoryOwner() == bot ? 0 : 1)
                .ThenBy(i => Vector2.DistanceSquared(i.WorldPosition, bot.WorldPosition))
                .ToList();
        }

        private static bool NoTake(Item item)
        {
            // Fabricator slots are tagged "don't take", but leftovers and finished batches are fair game here.
            if (InFabricator(item)) { return false; }
            for (var parent = item.Container; parent != null; parent = parent.Container)
            {
                if (parent.HasTag(DontTakeItems)) { return true; }
            }
            return false;
        }

        /// <summary>Picks ingredients for one batch; on success they are reserved. Returns the requirements that can't be met.</summary>
        internal static List<FabricationRecipe.RequiredItem> Gather(FabricationRecipe recipe, List<Item> pool, HashSet<Item> reserved, out List<Item> items)
        {
            items = new List<Item>();
            var missing = new List<FabricationRecipe.RequiredItem>();
            var taken = new HashSet<Item>(reserved);
            foreach (var req in recipe.RequiredItems)
            {
                for (int n = 0; n < req.Amount; n++)
                {
                    var item = pool.FirstOrDefault(i => !taken.Contains(i) && req.MatchesItem(i) && req.IsConditionSuitable(i.ConditionPercentage));
                    if (item == null)
                    {
                        missing.Add(req);
                        break;
                    }
                    taken.Add(item);
                    items.Add(item);
                }
            }
            if (missing.Count == 0) { reserved.UnionWith(items); }
            return missing;
        }

        /// <summary>The cure if everything is aboard, otherwise a missing ingredient one recipe down; else what's missing.</summary>
        private static Plan MakePlan(Character bot)
        {
            var plan = new Plan();
            if (bot == null || Cures.Count == 0) { return plan; }
            var fabs = Fabricators();
            var pool = Pool(bot);
            foreach (var recipe in Cures.SelectMany(c => c.FabricationRecipes.Values))
            {
                var fab = FabricatorFor(fabs, recipe, bot);
                if (fab == null) { continue; }
                plan.Fabricator ??= fab.Item.Name;
                var reserved = new HashSet<Item>();
                var missing = Gather(recipe, pool, reserved, out var items);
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
                            var subFab = FabricatorFor(fabs, subRecipe, bot);
                            if (subFab == null) { continue; }
                            var m = Gather(subRecipe, pool, reserved, out var subItems);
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
                bool player = c.IsOnPlayerTeam && !c.IsBot && !c.IsDead;
                bool corpse = c.IsDead && IsHusk(c);
                if (!player && !corpse) { continue; }
                if (c.Inventory.FindAllItems(i => req.MatchesItem(i), recursive: true).Count == 0) { continue; }
                return player ? $"{name}（{c.Name}身上有）" : $"{name}（{c.DisplayName}屍體上有）";
            }
            return name;
        }
    }
}
