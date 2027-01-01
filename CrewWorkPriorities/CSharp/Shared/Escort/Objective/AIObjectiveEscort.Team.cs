using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>On-demand team progress. Stopping the search, reaching the exit and having the kit are independent facts.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        /// <summary>Following is an intention. Count a rendezvous only on the same site, close to the leader.</summary>
        internal bool JoinedLeader => OutsideWithTeam && !character.IsIncapacitated && Charge != null &&
            (missionStation != null ? WithStationLeader() : InSortie(Charge) && CloseToCharge && Escort.RoomSub(Charge) == Escort.RoomSub(character));

        /// <summary>An escort can still be collecting gear on standby, or coming home while the leader is already aboard.</summary>
        internal string TeamProgress()
        {
            if (character.IsIncapacitated) { return "失去行動能力"; }
            if (IsDragging) { return "搬運傷員返船"; }
            if (Returning || job == Job.Home) { return "返船中"; }
            if (TeamRecalled && OnStandby) { return "已返船，等候領隊歸隊"; }
            if (Watching(Charge)) { return "複查止血效果"; }
            if (job == Job.Treat) { return "救治中"; }
            if (job == Job.Suit) { return "穿潛水衣中"; }
            if (job == Job.Kit && kitNeed != null) { return FetchingKit ? $"取用{kitNeed.Label}" : $"等待{kitNeed.Label}"; }
            return phase switch
            {
                Phase.Prepare => "整備中",
                Phase.Standby => "待命，暫未取件",
                Phase.Gather => Escort.IsAway(character) ? "集合中，仍在船外" : "集合中",
                Phase.Follow when missionStation != null && WithStationLeader() => "已與領隊會合",
                Phase.Follow when missionStation != null && InMissionStation(character) => "已進任務站，跟進中",
                Phase.Follow when missionStation != null && PathSteering?.CurrentPath?.Unreachable == true => "進站路線不通，正在重試",
                Phase.Follow when missionStation != null => "前往任務站",
                Phase.Follow => OutsideWithTeam ? "隨行中" : "尚未出艙",
                _ => "等待確認陪同對象"
            };
        }

        /// <summary>Read the current inventory. BuildNeeds can reload tools and NextKit can request a loan, so neither belongs here.</summary>
        internal string TeamKit()
        {
            var inventory = character.Inventory;
            if (inventory == null) { return "裝備待確認"; }
            var parts = new List<string>();
            bool dry = missionStation != null && DryStationWalk(Charge);
            if (dry) { parts.Add("乾路整備"); }
            if (character.NeedsAir && (!dry || DivingGear.WornDivingGear(character, out _) != null))
            {
                if (!character.IsImmuneToPressure && !HumanAIController.HasDivingSuit(character, 0f, requireOxygenTank: false, requireSuitablePressureProtection: false))
                {
                    parts.Add("未穿潛水衣");
                }
                if (DivingGear.WornDivingGear(character, out float level) != null)
                {
                    parts.Add(level < SuitTankMin ? $"氧氣 {level:0.#}%（整備需 {SuitTankMin:0}%）" : $"氧氣 {level:0.#}%");
                }
                else { parts.Add("供氧待確認"); }
                if (!dry && !Auto && inventory.FindItem(IsSpareTank, recursive: true) == null) { parts.Add("缺備用氧氣瓶"); }
            }
            if (Role == EscortRole.Guard) { TeamWeapons(parts, dry); }
            if (dry && Role != EscortRole.Medic) { return string.Join("、", parts); }
            // Reinforcements only fetch the rush kit. Other supplies are not part of their departure check.
            if (Auto) { return parts.Count == 0 ? "增援裝備待確認" : string.Join("、", parts); }
            if (Role == EscortRole.Guard && Lights.Settings.Enabled && !Lights.Has(character))
            {
                parts.Add(inventory.FindItem(i => Lights.Works(i, 5f), recursive: true) != null ? "照明待裝備" : "未配備可用照明");
            }
            if (Role == EscortRole.Assist && Escort.Settings.Collect && Escort.Settings.FreeSlots > 0)
            {
                parts.Add($"可收納空位 {FreePlaces()}/{Escort.Settings.FreeSlots}（出發目標）");
            }
            if (!dry && NeedsScooter && !OutsideLoad.UsesScooter(character))
            {
                parts.Add(inventory.FindItem(i => i.HasTag(Tags.Scooter), recursive: true) == null ? "缺推進器" : "推進器損壞或缺電");
            }
            if (NeedsCutter) { parts.Add(TeamCutter()); }
            foreach (var (roles, entry) in Escort.Settings.Kit)
            {
                if (!roles.Contains(Role)) { continue; }
                int count = Loadout.CountCarried(character, entry);
                if (count < entry.Count) { parts.Add($"缺{entry.Label}（{count}/{entry.Count}）"); }
            }
            return parts.Count > 0 ? string.Join("、", parts) : "已查項目無缺件";
        }

        /// <summary>Count only carried fuel. Asking Cutters.Score about an empty tool would search the ship for a refill.</summary>
        private string TeamCutter()
        {
            var tool = Cutters.Carried(character, ready: true) ?? character.Inventory.FindAllItems(Cutters.Is, recursive: true)
                .OrderByDescending(i => Cutters.CarriedFuel(character, i).Any()).ThenByDescending(Cutters.Speed).FirstOrDefault();
            if (tool == null) { return "缺可用切割器"; }
            int want = Cutters.Spares(tool, EscortCutting);
            var fuel = Cutters.CarriedFuel(character, tool).ToList();
            if (!Cutters.Ready(tool))
            {
                if (fuel.Count == 0) { return Cutters.NotReady(tool); }
                if (Escort.IsAway(character) && character.NeedsAir && fuel.Count == 1 && fuel[0].HasTag(Tags.OxygenSource))
                {
                    return $"{tool.Name}缺燃料（最後一瓶氧氣留給呼吸）";
                }
                return $"{tool.Name}待裝填{Cutters.FuelName(tool)}";
            }
            if (want == 0) { return $"{tool.Name}可用"; }
            string state = fuel.Count < want ? "備用不足" : "備用";
            return $"{tool.Name}可用，{Cutters.FuelName(tool)}{state} {fuel.Count}/{want}";
        }

        /// <summary>Show every carried gun separately. Rounds inside the other gun and rounds in storage are never spares.</summary>
        private void TeamWeapons(List<string> parts, bool dry)
        {
            var guns = character.Inventory.FindAllItems(CarriedGun, recursive: true);
            if (guns.Count == 0) { parts.Add("缺可用遠程武器"); }
            foreach (var item in guns)
            {
                var info = Weapons.Get(item);
                if (info.Ammo.Length == 0) { parts.Add($"{item.Name}彈藥需求待確認"); continue; }
                bool loaded = Armory.IsLoaded(item, character, info);
                float spare = Armory.SpareAmmo(character, info);
                string state = loaded ? "已裝填" : spare > 0f ? "待裝填" : "缺相容彈藥";
                if (dry) { parts.Add($"{item.Name}{state}，備彈 {spare:0.###}"); continue; }
                string reserve = spare < Escort.Settings.Ammo ? "備彈不足" : "備彈";
                parts.Add($"{item.Name}{state}，{reserve} {spare:0.###}/{Escort.Settings.Ammo}");
            }
        }
    }
}
