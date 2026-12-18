using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What the bots carry and do right now, and where things are.</summary>
    internal static partial class DevTest
    {
        /// <summary>Crate shelves of our sub, the crates on them and whether storage counts them as cabinets.</summary>
        private static string Shelves()
        {
            var sb = new StringBuilder("貨架：");
            int shelves = 0, crates = 0, stored = 0;
            foreach (var shelf in Item.ItemList.Where(i => !i.Removed && WorldState.IsCrewSub(i.Submarine) && i.ParentInventory == null &&
                i.GetComponent<ItemContainer>() is ItemContainer c && c.ItemsUseInventoryPlacement && !c.HideItems && Storage.IsStorageLike(i)))
            {
                shelves++;
                var inside = shelf.OwnInventory.AllItems.ToList();
                sb.Append($"\n  {shelf.Name} @ {Storage.HullName(shelf.CurrentHull)}（{inside.Count}/{shelf.GetComponent<ItemContainer>().Capacity}）：");
                foreach (var crate in inside)
                {
                    crates++;
                    bool box = Storage.IsStorage(crate);
                    if (box) { stored++; }
                    sb.Append($"{crate.Name}{(box ? "［收納櫃］" : "")}（{crate.OwnInventory?.AllItems.Count() ?? 0} 件） ");
                }
            }
            sb.Append($"\n  共 {shelves} 個貨架、{crates} 個箱子，其中 {stored} 個算收納櫃");
            return sb.ToString();
        }

        // ---------------- round scenarios ----------------

        /// <summary>Where a bot is (from the main sub's middle, metres), how fast it moves, and its path.</summary>
        private static string PathInfo(Character c)
        {
            var path = (c.AIController as HumanAIController)?.PathSteering?.CurrentPath;
            bool indoor = c.AIController?.SteeringManager is IndoorsSteeringManager;
            Vector2 at = Submarine.MainSub == null ? c.WorldPosition : c.WorldPosition - Submarine.MainSub.WorldPosition;
            var goTo = (c.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).OfType<AIObjectiveGoTo>().LastOrDefault();
            string target = goTo?.Target is Hull h ? Storage.HullName(h) : (goTo?.Target as Entity)?.ToString() ?? "無";
            return $"{c.Name} 在船中心 ({at.X / 100f:0.0}, {at.Y / 100f:0.0}) 公尺，速度 {c.AnimController.Collider.LinearVelocity.Length():0.0}，目標 {target}" +
                (goTo?.Target == null ? "" : $"（{Vector2.Distance(goTo.Target.WorldPosition, c.WorldPosition) / 100f:0.0} 公尺）") + $"，{(indoor ? "照路點" : "直線")}" +
                (path == null ? "，沒有路線" : $"，路線 {path.CurrentIndex + 1}/{path.Nodes.Count}{(path.Unreachable ? "（走不到）" : "")}{(path.Finished ? "（走完）" : "")}" +
                (path.CurrentNode is WayPoint node ? $" 下一點 #{node.ID} 差 ({(node.WorldPosition.X - c.WorldPosition.X) / 100f:0.0}, {(node.WorldPosition.Y - c.WorldPosition.Y) / 100f:0.0}){(node.ConnectedDoor is Door d ? $" {Doorways.Label(d)}{(d.IsOpen ? "開" : "關")}" : "")}" : ""));
        }

        private static IEnumerable<Character> ManagedBots() => Character.CharacterList.Where(c => Config.IsManagedBot(c) && c.CurrentHull != null);

        private static string Bots()
        {
            var sb = new StringBuilder("船員：");
            foreach (var c in ManagedBots())
            {
                var ai = (HumanAIController)c.AIController;
                var current = ai.ObjectiveManager.CurrentObjective;
                string what = current == null ? "無" : Executor.Trips.TryGet(current, out var info) ? info.Describe() : current.Identifier.Value;
                var suit = c.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear);
                sb.Append($"\n  {c.Name}[{c.Info?.Job?.Prefab.Identifier}] @{c.CurrentHull?.DisplayName?.Value} 做 {what} p={current?.Priority:0}" +
                    $"｜命令 {ai.ObjectiveManager.CurrentOrders.Count}｜{(suit != null ? $"穿著 {suit.Name}（氧氣 {suit.OwnInventory?.AllItems.Where(i => i.HasTag(Tags.OxygenSource)).Select(i => i.ConditionPercentage).DefaultIfEmpty(0).Max():0}%）" : "沒穿潛水衣")}");
            }
            return sb.ToString();
        }

        /// <summary>A bot's orders and objectives with their state (name: any part of it; empty: every bot, aboard or not).</summary>
        private static string Orders(string name)
        {
            var sb = new StringBuilder("指令與工作：");
            foreach (var c in Character.CharacterList.Where(c => Config.IsManagedBot(c) && (name.Length == 0 || c.Name.Contains(name))))
            {
                var m = ((HumanAIController)c.AIController).ObjectiveManager;
                sb.Append($"\n  {c.Name} @{(c.CurrentHull?.DisplayName?.Value ?? "船外")} sub={c.Submarine?.Info?.Name ?? "無"}｜目前 {m.CurrentObjective?.Identifier.Value ?? "無"} p={m.CurrentObjective?.Priority:0.#}｜強制 {m.ForcedOrder?.Identifier.Value ?? "無"}");
                foreach (var o in m.CurrentOrders)
                {
                    var ob = o?.Objective;
                    sb.Append($"\n    命令 {o?.Identifier.Value}（手動優先 {o?.ManualPriority}）→ {ob?.GetType().Name ?? "沒有目標"} p={ob?.Priority:0.#} 放棄={ob?.Abandon} 完成={ob?.IsCompleted}");
                }
                foreach (var o in m.Objectives.Where(o => o.Priority > 0f)) { sb.Append($"\n    工作 {o.Identifier.Value} p={o.Priority:0.#}"); }
            }
            return sb.ToString();
        }

        /// <summary>The loose weapons aboard as a bot ranks them (boarding value with its &lt;Arm&gt;, rounds it could have).</summary>
        private static string Arms(string name)
        {
            var bot = ManagedBots().FirstOrDefault(c => name.Length == 0 || c.Name.Contains(name));
            var arm = bot == null ? null : Config.GetProfile(bot)?.Arm;
            if (bot == null || arm == null) { return "沒有這個 bot 或它沒有 <Arm>"; }
            var sb = new StringBuilder($"武器評分（{bot.Name}，順位 {arm.Rank}，ammo {arm.Ammo}）：");
            var held = Armory.BestHeld(bot, arm, out float heldScore);
            sb.Append($"\n  身上：{held?.Name ?? "無"}（{heldScore:0.#}）｜{Sidearm.Summary()}");
            var rows = Item.ItemList.Where(Armory.IsLoose)
                .Select(i => (Item: i, Info: Weapons.Get(i), Score: Armory.Rated(arm, i, bot, arm.Ammo, canFetch: true)))
                .OrderByDescending(r => r.Score ?? -1f).Take(12);
            foreach (var (item, info, score) in rows)
            {
                float rounds = Armory.Rounds(item, bot, info, canFetch: true);
                sb.Append($"\n  {item.Name}[{item.Prefab.Identifier}] 排名 {info.Score:0}｜{(info.Ammo.Length == 0 ? "不用彈藥" : $"彈藥 {rounds:0.##} 份（槍裡 {Armory.LoadedAmmo(item, info):0.##}）")}" +
                    $"｜評分 {(score is float s ? s.ToString("0.#") : "沒用（空槍又沒彈藥）")}{(Armory.IsLocked(item, bot) ? "｜上鎖" : "")}");
            }
            return sb.ToString();
        }

        private static string Inventories()
        {
            var sb = new StringBuilder("身上物品：");
            foreach (var c in ManagedBots())
            {
                var inv = c.Inventory;
                int free = Enumerable.Range(0, inv.Capacity).Count(i => inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null);
                sb.Append($"\n  {c.Name}（背包空位 {free}）：");
                for (int i = 0; i < inv.Capacity; i++)
                {
                    var items = inv.GetItemsAt(i).ToList();
                    if (items.Count == 0) { continue; }
                    var first = items[0];
                    string inside = first.OwnInventory != null && first.OwnInventory.AllItems.Any()
                        ? $"［{string.Join("、", first.OwnInventory.AllItems.GroupBy(x => x.Name).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key))}］" : "";
                    sb.Append($"{inv.SlotTypes[i]}:{first.Name}{(items.Count > 1 ? $"×{items.Count}" : "")}{inside} ");
                }
            }
            return sb.ToString();
        }

        private static bool Prefab(string id, out ItemPrefab prefab)
        {
            if (ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out prefab)) { return true; }
            Log($"沒有物品 {id}", Color.Orange);
            return false;
        }
    }
}
