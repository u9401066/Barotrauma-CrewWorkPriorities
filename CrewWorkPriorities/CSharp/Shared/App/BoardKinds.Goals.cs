using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Join existing owners at the composition root. No new scans for threats, cargo, damage or injuries.</summary>
    internal static partial class BoardKinds
    {
        /// <summary>Only held resources or active leads impose a wait. Never impose a sequence on unrelated tasks.</summary>
        internal static GoalRule RequirementOf(WorkKey key)
        {
            if (key.Kind == WorkKind.StowSuit)
            {
                return new GoalRule(new WorkKey(WorkKind.SuitUp, key.Target), GoalCondition.WaitForRelease, "等穿戴任務結束");
            }
            if (key.Kind != WorkKind.Job) { return default; }
            return (ErrandSource)key.Sub switch
            {
                ErrandSource.NestGuard => new GoalRule(new WorkKey(WorkKind.Job, key.Target, (int)ErrandSource.NestBurn),
                    GoalCondition.NeedsHand, "等人接手清巢"),
                ErrandSource.DoorRestore => new GoalRule(PressureDoors.CloseKey(key.Target),
                    GoalCondition.WaitForRelease, "等隔水任務解除"),
                _ => default
            };
        }

        /// <summary>Composite keys retain their slot. Avoid guessing the leader or the patient from an item's id.</summary>
        internal static GoalLink GoalOf(WorkKey key)
        {
            int id = key.Target;
            switch (key.Kind)
            {
                case WorkKind.Treat:
                    return new GoalLink(GoalKind.Care, id, key.Sub switch
                    {
                        0 => "主救", Resuscitation.FetchSub => "取藥", Patients.BackOffSub => "避險", _ => "醫療支援"
                    });
                case WorkKind.Carry: return new GoalLink(GoalKind.Care, id, "搬運傷患");
                case WorkKind.SeekCare: return new GoalLink(GoalKind.Care, id, "求醫");
                case WorkKind.SelfCare: return new GoalLink(GoalKind.Care, id, "自行處理");
                case WorkKind.Help: return new GoalLink(GoalKind.Care, id, "送藥");
                case WorkKind.Extract: return new GoalLink(GoalKind.Care, id, "後送");
                case WorkKind.Boarding: return new GoalLink(GoalKind.Sortie, id, "登艦護衛");
                case WorkKind.Gun: return key.Sub == 0 ? new GoalLink(GoalKind.Battle, 0, "砲位") : new GoalLink(GoalKind.Watch, 0, "砲位輪值");
                case WorkKind.Helm: return new GoalLink(GoalKind.Watch, 0, "駕駛");
                case WorkKind.Standby: return key.Sub == 1 ? new GoalLink(GoalKind.Battle, 0, "損管待命") : new GoalLink(GoalKind.Watch, 0, "醫護待命");
                case WorkKind.Keep: return new GoalLink(GoalKind.Watch, 0, "留守");
                case WorkKind.SuitUp: return new GoalLink(GoalKind.Protection, id, "穿戴");
                case WorkKind.StowSuit: return new GoalLink(GoalKind.Protection, id, "歸還");
                case WorkKind.Fuel:
                case WorkKind.FireTeam:
                case WorkKind.DamageDuty:
                case WorkKind.DoorJob: return Dispatch.DamageGoal(key);
                case WorkKind.Deliver: return PlayerRequests.GoalFor(key);
                case WorkKind.Restock:
                    var task = (HomeTask)key.Sub;
                    var stock = StockTargets.StockGoalKey(key);
                    if (!string.IsNullOrEmpty(stock)) { return new GoalLink(GoalKind.Stock, 0, HomeTasks.Label(task), stock); }
                    return new GoalLink(task switch
                    {
                        HomeTask.Clean or HomeTask.Tidy => GoalKind.Cleanup,
                        HomeTask.Return or HomeTask.Spares or HomeTask.Aboard => GoalKind.Cargo,
                        HomeTask.Wire => GoalKind.Repair,
                        _ => GoalKind.Stock
                    }, id, HomeTasks.Label(task));
                case WorkKind.Cover:
                    var primary = Minds.CoveredTask(key);
                    if (primary.IsEmpty || primary.Kind == WorkKind.Cover) { return default; }
                    var owner = GoalOf(primary);
                    return owner.Kind == GoalKind.None ? default : new GoalLink(owner.Kind, owner.Target, "掩護", owner.StockKey);
                case WorkKind.Errand:
                case WorkKind.Job: return GoalOfJob(key);
                default: return default;
            }
        }

        /// <summary>Owner-specific ids are decoded by the publisher. A one-person errand may have no cooperative goal.</summary>
        private static GoalLink GoalOfJob(WorkKey key)
        {
            int id = key.Target;
            var source = (ErrandSource)key.Sub;
            switch (source)
            {
                case ErrandSource.TurretAmmo: return new GoalLink(GoalKind.Battle, 0, "搬運砲彈");
                case ErrandSource.AmmoKeeper: return new GoalLink(Gunnery.MusteringNow ? GoalKind.Battle : GoalKind.Armory, 0, "彈藥庫存");
                case ErrandSource.Quartermaster: return new GoalLink(GoalKind.Armory, 0, "軍需");
                case ErrandSource.Sidearm: return new GoalLink(GoalKind.Armory, 0, "隨身武器");
                case ErrandSource.RackLoad: return new GoalLink(GoalKind.Armory, 0, "槍架裝彈");
                case ErrandSource.CombatGear: return new GoalLink(GoalKind.Armory, 0, "戰鬥裝具");
                case ErrandSource.BatteryCharge:
                case ErrandSource.PowerRepair:
                case ErrandSource.DoorRestore: return Dispatch.DamageGoal(key);
                case ErrandSource.Sortie:
                    int leader = Escort.SortieLeader(key);
                    return leader == 0 ? default : new GoalLink(GoalKind.Sortie, leader, "增援");
                case ErrandSource.Surgery: return new GoalLink(GoalKind.Care, id, "手術");
                case ErrandSource.SurgeryClose: return new GoalLink(GoalKind.Care, id, "收刀");
                case ErrandSource.CareFollowUp: return new GoalLink(GoalKind.Care, id, "複查");
                case ErrandSource.OutsideRescue: return new GoalLink(GoalKind.Care, id, "出艙救援");
                case ErrandSource.BuddyAid:
                    return id > 0 && id <= ushort.MaxValue && Entity.FindEntityByID((ushort)id) is Character
                        ? new GoalLink(GoalKind.Care, id, "供氧") : new GoalLink(GoalKind.Door, id, "救援開門");
                case ErrandSource.Teamwork: return Teamwork.GoalFor(key);
                case ErrandSource.StationWounded: return new GoalLink(GoalKind.Station, 0, "撤離傷患");
                case ErrandSource.StationRetreat: return new GoalLink(GoalKind.Station, 0, "撤回");
                case ErrandSource.NestBurn: return new GoalLink(GoalKind.Nest, id, "清巢");
                case ErrandSource.NestGuard: return new GoalLink(GoalKind.Nest, id, "清巢掩護");
                case ErrandSource.Recall: return new GoalLink(GoalKind.Departure, 0, "召回");
                case ErrandSource.BackAboard: return new GoalLink(GoalKind.Departure, 0, "登船");
                case ErrandSource.WreckSalvage:
                    int site = WreckSalvage.SourceSite(key);
                    return site == 0 ? default : new GoalLink(GoalKind.Salvage, site, "搜回物資");
                case ErrandSource.Investigation: return new GoalLink(GoalKind.Survey, id, "查證");
                case ErrandSource.BulkHaul: return new GoalLink(GoalKind.Cargo, id, "整箱搬運");
                case ErrandSource.FloorSweep: return new GoalLink(GoalKind.Cargo, id, "拾回");
                case ErrandSource.StockMove:
                case ErrandSource.StockCraft:
                    string stock = StockLedger.StockGoalKey(key);
                    string role = source == ErrandSource.StockMove ? "搬運補庫" : "製作補庫";
                    return string.IsNullOrEmpty(stock) ? new GoalLink(GoalKind.Stock, id, role) : new GoalLink(GoalKind.Stock, 0, role, stock);
                case ErrandSource.Lending: return key.Kind == WorkKind.Job && id > 255 ? new GoalLink(GoalKind.Supply, id >> 8, "借用裝備") : default;
                case ErrandSource.HuskCure: return new GoalLink(GoalKind.Clinic, 0, "製作抗寄生藥");
                case ErrandSource.Crafting:
                    // CrisisJob.Offer keys both making and collecting by patient. PublishNormal, even on standby, keys by sub.
                    return key.Kind == WorkKind.Job && id > 0 && id <= ushort.MaxValue && Entity.FindEntityByID((ushort)id) is Character
                        ? new GoalLink(GoalKind.Care, id, "急救備藥") : new GoalLink(GoalKind.Clinic, 0, "製藥");
                case ErrandSource.WardRound: return new GoalLink(GoalKind.Clinic, 0, "巡診");
                case ErrandSource.BloodBank: return new GoalLink(GoalKind.Clinic, id, "備血");
                case ErrandSource.BloodTyping: return new GoalLink(GoalKind.Clinic, id, "驗血型");
                case ErrandSource.Clearing: return new GoalLink(GoalKind.Cleanup, id, "清空製造台");
                case ErrandSource.CarryBack: return new GoalLink(GoalKind.Cargo, id, "交還物資");
                case ErrandSource.EmptiesTrip: return new GoalLink(GoalKind.Cargo, id, "回收空罐");
                case ErrandSource.Recharge: return new GoalLink(GoalKind.Stock, id, "更換消耗品");
                case ErrandSource.Extinguisher: return new GoalLink(GoalKind.Stock, id, "補充滅火器");
                case ErrandSource.UpkeepRound: return new GoalLink(GoalKind.Repair, 0, "巡修");
                case ErrandSource.Overhaul: return new GoalLink(GoalKind.Repair, id, "保養");
                case ErrandSource.Refuel: return new GoalLink(GoalKind.Stock, id, "補燃料或氧氣");
                case ErrandSource.DoorPatrol: return new GoalLink(GoalKind.Door, id, "巡門");
                case ErrandSource.Conversation: return new GoalLink(GoalKind.Dialogue, id, "請示");
                case ErrandSource.CrewMake: return new GoalLink(GoalKind.Supply, id, "接單製作");
                case ErrandSource.CrewCollect: return new GoalLink(GoalKind.Supply, id, "領取成品");
                case ErrandSource.OreChoice: return new GoalLink(GoalKind.Cargo, id, "礦石加工");
                // Retired codes, personal pockets and a fallback keyed by welder rather than a known breach.
                case ErrandSource.Foam:
                case ErrandSource.Restock:
                case ErrandSource.Tidy:
                case ErrandSource.OutsideWeld: return default;
                case ErrandSource.StorageMove: return new GoalLink(GoalKind.Cargo, id, "移庫");
                case ErrandSource.PostBattle: return new GoalLink(GoalKind.Refit, 0, "戰後整理");
                // Pressure isolation and legacy fuel work have publisher-owned keys.
                default: return Dispatch.DamageGoal(key);
            }
        }
    }
}
