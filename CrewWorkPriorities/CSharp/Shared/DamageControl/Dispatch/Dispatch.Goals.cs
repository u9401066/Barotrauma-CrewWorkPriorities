using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>Group the published damage-control tasks using their real targets and the last measured flood boundaries.</summary>
    internal static partial class Dispatch
    {
        /// <summary>The key stays unique per worker. Only the incident shared by the workers is grouped here.</summary>
        internal static GoalLink DamageGoal(WorkKey key)
        {
            int id = key.Target;
            if (id <= 0 || id > ushort.MaxValue) { return default; }
            switch (key.Kind)
            {
                case WorkKind.FireTeam:
                    return new GoalLink(GoalKind.Fire, id, key.Sub == WorkKey.OpenSub(0) ? "火場警報" : "滅火");
                case WorkKind.Fuel:
                    return new GoalLink(GoalKind.Power, id, "爐控與燃料");
                case WorkKind.DamageDuty:
                    offered.TryGetValue(key, out var duty);
                    return DutyGoal(key, duty);
                case WorkKind.DoorJob:
                    return DoorGoal(id, DoorIntents.PublishedIntent(DoorForGoal(id)));
                case WorkKind.Errand:
                    return key.Equals(ReactorFuel.RodClaimKey(id)) ? new GoalLink(GoalKind.Power, id, "換棒") : default;
                case WorkKind.Job:
                    if (key.Equals(PressureDoors.CloseKey(id)))
                    {
                        var wet = PressureDoors.WetSide(DoorForGoal(id));
                        return wet != null ? FloodGoal(wet.ID, "隔水") : new GoalLink(GoalKind.Door, id, "隔水");
                    }
                    switch ((ErrandSource)key.Sub)
                    {
                        case ErrandSource.DoorRestore: return new GoalLink(GoalKind.Restore, id, "重開");
                        case ErrandSource.BatteryCharge: return new GoalLink(GoalKind.Battery, id, "充電");
                        case ErrandSource.PowerRepair:
                            var blocker = Entity.FindEntityByID((ushort)id) as Item;
                            int pool = DamageControl.FloodAnchor(PowerFeed.BlockedPumpRoom(blocker));
                            return pool > 0 ? new GoalLink(GoalKind.Flood, pool, "泵浦復電") : new GoalLink(GoalKind.Power, id, "修復供電");
                        default: return default;
                    }
                default: return default;
            }
        }

        /// <summary>Seal hands target a gap, pump hands target an item. Merge them only with measured proof of a common pool.</summary>
        private static GoalLink DutyGoal(WorkKey key, BoardDuty task)
        {
            int id = key.Target;
            switch ((Duty)WorkKey.Family(key.Sub))
            {
                case Duty.Seal:
                    return WaterDuty(key, task?.Target is Gap gap ? DamageControl.FloodAnchor(task.Site, gap) : 0);
                case Duty.Pumps:
                    return WaterDuty(key, DamageControl.FloodAnchor(task?.Site));
                case Duty.Power:
                    return new GoalLink(GoalKind.Power, id, task?.Target is Item reactor && reactor.Condition <= 0f ? "修復反應爐" : "爐控");
                case Duty.PowerFeed: return new GoalLink(GoalKind.Power, id, "修復供電");
                case Duty.Air: return new GoalLink(GoalKind.Repair, id, "恢復供氧");
                case Duty.Device:
                    if (task?.Target is Item item && item.GetComponent<Pump>() != null)
                    {
                        int pool = DamageControl.FloodAnchor(task.Site);
                        if (pool > 0) { return new GoalLink(GoalKind.Flood, pool, "修泵"); }
                    }
                    return new GoalLink(GoalKind.Repair, id, "修復設備");
                default: return default;
            }
        }

        /// <summary>Without a shared pool, one gap's hands still work together. A pump is never proof of a sealed breach.</summary>
        internal static GoalLink WaterDuty(WorkKey key, int pool)
        {
            bool seal = WorkKey.Family(key.Sub) == (int)Duty.Seal;
            return new GoalLink(seal && pool <= 0 ? GoalKind.Leak : GoalKind.Flood,
                pool > 0 ? pool : key.Target, seal ? "封堵" : "排水");
        }

        private static Door DoorForGoal(int id) =>
            (Entity.FindEntityByID((ushort)id) as Item)?.GetComponent<Door>();

        /// <summary>The source is the burning or wet room. The task's travel site can be the safe room on the opposite side.</summary>
        internal static GoalLink DoorGoal(int id, DoorIntent intent)
        {
            if (intent.Want == DoorWant.Close && intent.Source > 0 && intent.Source <= ushort.MaxValue)
            {
                if (intent.Why == DoorWhy.Fire) { return new GoalLink(GoalKind.Fire, intent.Source, "隔火"); }
                if (intent.Why is DoorWhy.Flood or DoorWhy.Pressure) { return FloodGoal(intent.Source, "隔水"); }
            }
            if (intent.Want == DoorWant.Open && intent.Why == DoorWhy.Restore) { return new GoalLink(GoalKind.Restore, id, "重開"); }
            return new GoalLink(GoalKind.Door, id, intent.Want == DoorWant.Open ? "開門" : intent.Want == DoorWant.Close ? "關門" : "門控");
        }

        private static GoalLink FloodGoal(int wet, string role)
        {
            int anchor = DamageControl.FloodAnchor(Entity.FindEntityByID((ushort)wet) as Hull);
            return new GoalLink(GoalKind.Flood, anchor > 0 ? anchor : wet, role);
        }
    }
}
