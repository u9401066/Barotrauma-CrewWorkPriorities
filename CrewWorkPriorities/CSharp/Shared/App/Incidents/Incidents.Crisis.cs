using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Damage control and the reactors.</summary>
    internal static partial class Incidents
    {
        private static void UpdateCrisis()
        {
            if (!DamageControl.Active)
            {
                if (crisisKey != null) { Log("損管：解除"); }
                crisisKey = null;
                return;
            }
            var reasons = new List<string>();
            if (DamageControl.ReactorBroken) { reasons.Add("反應爐損毀"); }
            if (DamageControl.Breaches > 0) { reasons.Add($"破洞 {DamageControl.Breaches}"); }
            if (DamageControl.FloodedRooms > 0) { reasons.Add($"淹水 {DamageControl.FloodedRooms} 間"); }
            if (DamageControl.StaleRooms > 0) { reasons.Add($"缺氧 {DamageControl.StaleRooms} 間"); }
            if (reasons.Count == 0) { reasons.Add("剛解除，觀察中"); }

            string power = DamageControl.ReactorOnline ? "反應爐供電"
                : DamageControl.Battery < 0f ? "全船斷電（沒有可用電池）"
                : $"電池 {DamageControl.Battery * 100f:0}%";
            // The dispatch's stage (by the clocks); with it off, 2.17.1's base-first stages.
            string stage = Dispatch.Settings.Enabled && Dispatch.Stage.Length > 0 ? Dispatch.Stage
                : DamageControl.ReactorUrgent ? "反應爐優先（沒有反應爐電力、電池不足）" + (DamageControl.BaseSealed ? "" : "，其他人封住據點破洞")
                : !DamageControl.BaseSealed ? "封住據點破洞" + (DamageControl.ReactorOnline ? "" : "（電池撐著）")
                : "恢復電力與維生（由據點往外修）";
            var baseNames = DamageControl.BaseHulls.Select(Place).Distinct().ToList();
            string baseRooms = Rooms(DamageControl.BaseHulls);
            string nextRooms = Rooms(DamageControl.NextHulls.Where(h => !baseNames.Contains(Place(h))));
            string key = string.Join("|",
                DamageControl.ReactorBroken, DamageControl.Breaches > 0, DamageControl.FloodedRooms > 0, DamageControl.StaleRooms > 0,
                DamageControl.ReactorOnline, DamageControl.ReactorUrgent, DamageControl.BaseSealed, baseRooms, stage.Split('（')[0]);
            double now = Timing.TotalTime;
            if (key == crisisKey || (crisisKey != null && now - crisisLoggedAt < SummaryInterval)) { return; }
            Log($"損管：{(crisisKey == null ? "啟動" : "更新")}（{string.Join("、", reasons)}）｜電力：{power}｜階段：{stage}" +
                $"｜據點：{baseRooms}｜下一圈：{nextRooms}");
            crisisKey = key;
            crisisLoggedAt = now;
        }

        // ---------------------------------------------------------------- reactor

        private static void UpdateReactors(List<Character> bots)
        {
            reactors.Clear();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine) || WorldState.IsDecor(item)) { continue; }
                var reactor = item.GetComponent<Reactor>();
                if (reactor == null) { continue; }
                if (reactor.AvailableFuel > 0f) { fueledReactors.Add(item.ID); }
                reactors.Add((item, reactor));
            }
            foreach (var (item, reactor) in reactors)
            {
                if (fueledReactors.Count > 0 && !fueledReactors.Contains(item.ID)) { continue; }
                string state = item.Condition <= 0f ? "損毀"
                    : ShipFacts.IsOverheating(reactor) ? "過熱"
                    : reactor.AvailableFuel <= 0f ? "沒燃料"
                    : !reactor.PowerOn ? "關閉"
                    : reactor.FissionRate < 1f ? "未反應"
                    : reactor.TurbineOutput <= 1f ? "沒輸出"
                    : "運轉中";
                string numbers = $"耐久 {item.ConditionPercentage:0}% 燃料 {reactor.AvailableFuel:0} 分裂 {reactor.FissionRate:0} 渦輪 {reactor.TurbineOutput:0} 溫度 {reactor.Temperature:0}" +
                    (reactor.AutoTemp ? " 自動" : " 手動");
                Track($"r{item.ID}", $"反應爐 {Label(item)}", state, state != "運轉中", numbers, () => Operators(item, reactor, bots), double.MaxValue);
            }
        }

        private static (string Key, string Text) Operators(Item item, Reactor reactor, List<Character> bots)
        {
            var keys = new List<string>();
            var parts = new List<string>();
            var player = Character.CharacterList.FirstOrDefault(c => c.IsPlayer && !c.IsDead && c.SelectedItem == item);
            if (player != null)
            {
                keys.Add("player");
                parts.Add($"玩家 {player.Name} 在控制台");
            }
            else if (reactor.LastUserWasPlayer)
            {
                keys.Add("lastplayer");
                parts.Add("上次由玩家操作（原版 bot 不會自動接手）");
            }
            var hand = DamageControl.ReactorHand(item);
            foreach (var bot in bots)
            {
                var manager = Manager(bot);
                var operate = manager.Objectives
                    .Concat(manager.CurrentOrders.Select(o => o.Objective))
                    .OfType<AIObjectiveOperateItem>()
                    .FirstOrDefault(o => o.Component?.Item == item);
                if (operate == null) { continue; }
                bool operating = manager.CurrentObjective == operate;
                string tag = bot == hand ? "（指定接手）" : "";
                keys.Add($"{bot.ID}:{(operating ? "op" : operate.Priority > 0f ? "queued" : "idle")}{(bot == hand ? ":hand" : "")}");
                parts.Add(operating
                    ? $"{bot.Name}{tag} 操作中"
                    : $"{bot.Name}{tag} 排程 p={operate.Priority:0}（在做 {Busy(manager)}）");
            }
            if (parts.Count == 0) { return ("none", "沒有 bot 負責操作"); }
            if (!keys.Any(k => k.Contains(':'))) { parts.Add("沒有 bot 負責操作"); }
            return (string.Join(",", keys), string.Join("；", parts));
        }
    }
}
