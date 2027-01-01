using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Compare the team view with the orders and objectives held by the game, including the return leg.</summary>
    internal static partial class DevTest
    {
        /// <summary>Check current membership, the guard with no gun, and that looking did not move equipment or add work.</summary>
        private static void EscortTeamSmoke()
        {
            if (!Config.IsAuthority || !Config.Enabled || !Escort.Settings.Enabled) { return; }
            var members = new List<AIObjectiveEscort>();
            foreach (var bot in Character.CharacterList.Where(Config.IsManagedBot))
            {
                if (bot.AIController is not HumanAIController ai || ai.ObjectiveManager == null) { continue; }
                var manager = ai.ObjectiveManager;
                var order = manager.CurrentOrders.Select(o => o?.Objective).OfType<AIObjectiveEscort>().FirstOrDefault()
                    ?? manager.Objectives.OfType<AIObjectiveEscort>().FirstOrDefault(e => e.Auto && !e.Abandon);
                if (order != null && !order.Abandon) { members.Add(order); }
            }
            if (members.Count == 0) { return; }

            var items = members.Where(e => e.character.Inventory != null)
                .SelectMany(e => e.character.Inventory.FindAllItems(i => true, recursive: true))
                .Select(i => (Item: i, Before: i.ParentInventory, Condition: i.Condition)).ToList();
            var slots = members.Where(e => e.character.Inventory != null).Select(e => e.character.Inventory)
                .SelectMany(inv => Enumerable.Range(0, inv.Capacity).Select(index => (Inventory: inv, Index: index, Before: inv.GetItemAt(index)))).ToList();
            var managers = members.Select(e => ((HumanAIController)e.character.AIController).ObjectiveManager)
                .Select(m => (Manager: m, Before: m.Objectives.ToArray())).ToList();
            var lines = Escort.TeamReport().Split('\n');
            Check("外勤整備：查看分隊不會搬動裝備或改派工作",
                items.All(x => x.Item.ParentInventory == x.Before && x.Item.Condition == x.Condition) &&
                slots.All(x => x.Inventory.GetItemAt(x.Index) == x.Before) && managers.All(x => x.Manager.Objectives.SequenceEqual(x.Before)));
            foreach (var group in members.Where(e => e.Charge != null).GroupBy(e => e.Charge))
            {
                var header = lines.FirstOrDefault(s => s.StartsWith($"領隊 #{group.Key.ID} ", StringComparison.Ordinal));
                // At the hatch the animation can know the room one frame before the character does.
                var team = group.Select(e => e.character).ToList();
                if (team.Any(c => c.CurrentHull == null && c.AnimController?.CurrentHull != null || c.CurrentHull != null && c.CurrentHull.Submarine != c.Submarine)) { continue; }
                int aboard = team.Count(c => !c.IsDead && c.CurrentHull != null && WorldState.IsCrewSub(c.Submarine));
                Check("外勤整備：按領隊點名，只算進入船艙的隊員", header?.Contains($"隊員在船上 {aboard}/{team.Count}") == true, group.Key.Name);
            }
            foreach (var escort in members)
            {
                var bot = escort.character;
                var matches = lines.Where(s => s.StartsWith($"  #{bot.ID} ", StringComparison.Ordinal)).ToArray();
                Check("外勤整備：每位有陪同命令或增援工作的船員只出現一次", matches.Length == 1, bot.Name);
                if (matches.Length != 1) { continue; }
                string row = matches[0];
                if (escort.Charge != null)
                {
                    var header = lines.TakeWhile(s => s != row).LastOrDefault(s => !s.StartsWith("  ", StringComparison.Ordinal));
                    Check("外勤整備：歸在目前陪同的領隊下", header?.StartsWith($"領隊 #{escort.Charge.ID} ", StringComparison.Ordinal) == true, bot.Name);
                }
                if (escort.Returning && !bot.IsIncapacitated) { Check("外勤整備：返船途中仍標示返船", row.Contains("返船"), bot.Name); }
                if (HomeScope.IsAtHome(bot) || escort.Returning || escort.IsDragging || escort.Treating != null || bot.IsIncapacitated)
                {
                    Check("外勤整備：留船、返航、搬運或倒地不算掩護", !escort.CanCover && !row.Contains("可就近掩護"), bot.Name);
                }
                if (escort.CanCover)
                {
                    Check("外勤整備：掩護須已會合且仍有可用槍彈", escort.JoinedLeader &&
                        !escort.Avoiding && Armory.FieldGun(bot) != null && row.Contains("可就近掩護"), bot.Name);
                }
                if (bot.Inventory != null) { EscortKitCheck(escort, row); }
            }
        }

        /// <summary>Compare the view to the actual devices and the armory's carried-only round count.</summary>
        private static void EscortKitCheck(AIObjectiveEscort escort, string row)
        {
            var bot = escort.character;
            if (escort.Role == EscortRole.Guard)
            {
                var guns = bot.Inventory.FindAllItems(i => Weapons.IsWeapon(i) && Weapons.Get(i).Ranged && Weapons.Works(i), recursive: true);
                if (guns.Count == 0)
                {
                    Check("外勤整備：沒有可用遠程武器的護衛仍列缺件", !escort.HasGun && !escort.CanCover && row.Contains("缺可用遠程武器"), bot.Name);
                }
                else if (guns.Count == 1)
                {
                    var gun = guns.First();
                    var info = Weapons.Get(gun);
                    if (info.Ammo.Length == 0)
                    {
                        Check("外勤整備：彈藥需求未知不報有彈或缺彈", row.Contains("彈藥需求待確認") && !escort.HasRounds && Armory.FieldGun(bot) == null && !row.Contains("缺相容彈藥"), bot.Name);
                    }
                    else if (Armory.Rounds(gun, bot, info, canFetch: false) <= 0f)
                    {
                        Check("外勤整備：不能靠櫃內彈藥或錯誤彈匣提供掩護", !escort.CanCover && !escort.HasRounds && row.Contains("缺相容彈藥"), bot.Name);
                    }
                    else if (Armory.IsLoaded(gun, bot, info))
                    {
                        Check("外勤整備：已裝彈的槍不報缺彈", escort.HasRounds && row.Contains("已裝填") && !row.Contains("缺相容彈藥"), bot.Name);
                    }
                }
            }
            if (escort.Auto) { return; }
            if (Escort.Settings.Scooter && OutsideLoad.UsesScooter(escort.Charge))
            {
                var scooters = bot.Inventory.FindAllItems(i => i.HasTag(Tags.Scooter), recursive: true);
                if (scooters.Count == 0) { Check("外勤整備：領隊使用推進器時核對缺件", row.Contains("缺推進器"), bot.Name); }
                else if (scooters.All(i => i.Condition <= 0f || !i.ContainedItems.Any(b => b.Condition > 1f)))
                {
                    Check("外勤整備：損壞或沒電的推進器不可用", row.Contains("推進器損壞或缺電"), bot.Name);
                }
            }
            if (escort.Role == EscortRole.Assist && Escort.Settings.Mine && Escort.Settings.Collect)
            {
                var tools = bot.Inventory.FindAllItems(Cutters.Is, recursive: true);
                if (tools.Count == 0) { Check("外勤整備：沒有切割器", row.Contains("缺可用切割器"), bot.Name); }
                else if (tools.Count == 1 && !Cutters.Ready(tools.First()))
                {
                    string name = $"{tools.First().Name}";
                    Check("外勤整備：未上燃料的切割器不能報可用", row.Contains(name) && !row.Contains($"{name}可用"), bot.Name);
                }
            }
        }
    }
}
