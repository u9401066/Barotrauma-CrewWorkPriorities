using Barotrauma;
using Barotrauma.Items.Components;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Damage goals, final door permission and a delayed former operator ending after a replacement took over.</summary>
    internal static partial class DevTest
    {
        internal static void DamageGoalChecks()
        {
            bool Same(GoalLink a, GoalLink b) => a.Kind != GoalKind.None && a.Kind == b.Kind && a.Target == b.Target;
            WorkKey Duty(Dispatch.Duty kind, int target, int hand = 0) =>
                new WorkKey(WorkKind.DamageDuty, target, (int)kind * WorkKey.FamilySlots + hand);
            var fire = Dispatch.DamageGoal(new WorkKey(WorkKind.FireTeam, 61001, 0));
            var second = Dispatch.DamageGoal(new WorkKey(WorkKind.FireTeam, 61001, 1));
            var alert = Dispatch.DamageGoal(new WorkKey(WorkKind.FireTeam, 61001, WorkKey.OpenSub(0)));
            var isolate = Dispatch.DoorGoal(61002, new DoorIntent(DoorWant.Close, Layer.Ship, 1f, DoorWhy.Fire, 61001, 1));
            var restore = Dispatch.DoorGoal(61002, new DoorIntent(DoorWant.Open, Layer.Rest, 0f, DoorWhy.Restore, 61002, 2));
            Check("損管：同室滅火與隔火門按火源合組，未派警報不冒充滅火員",
                fire.Kind == GoalKind.Fire && Same(fire, second) && Same(fire, isolate) && Same(alert, fire) &&
                fire.Role != alert.Role && fire.Role != isolate.Role && !Same(fire, Dispatch.DamageGoal(new WorkKey(WorkKind.FireTeam, 61002))));
            var close = Dispatch.DamageGoal(PressureDoors.CloseKey(61002));
            Check("損管：隔水、隔火、重開同一扇門的目標不同，舊版重開鍵仍歸同一門",
                !Same(isolate, restore) && !Same(close, restore) && restore.Kind == GoalKind.Restore &&
                Same(restore, Dispatch.DamageGoal(new WorkKey(WorkKind.Job, 61002, (int)ErrandSource.DoorRestore))));
            var gap = Duty(Dispatch.Duty.Seal, 61003);
            var otherHand = Duty(Dispatch.Duty.Seal, 61003, 1);
            var pump = Duty(Dispatch.Duty.Pumps, 61004);
            var seal = Dispatch.WaterDuty(gap, 61100);
            var drain = Dispatch.WaterDuty(pump, 61100);
            Check("損管：同水池封堵、抽水各有工作，斷開連通後不再誤合併",
                seal.Kind == GoalKind.Flood && Same(seal, drain) && seal.Role != drain.Role &&
                !Same(seal, Dispatch.WaterDuty(pump, 61101)) && !Same(Dispatch.WaterDuty(gap, 0), Dispatch.WaterDuty(pump, 0)));
            Check("損管：同破口兩名焊工共用目標，不合併工作鍵",
                !gap.Equals(otherHand) && Same(Dispatch.DamageGoal(gap), Dispatch.DamageGoal(otherHand)) &&
                !Same(Dispatch.DamageGoal(gap), Dispatch.DamageGoal(Duty(Dispatch.Duty.Seal, 61005))));
            var controls = Dispatch.DamageGoal(new WorkKey(WorkKind.Fuel, 61006));
            var rod = Dispatch.DamageGoal(ReactorFuel.RodClaimKey(61006));
            var power = Dispatch.DamageGoal(Duty(Dispatch.Duty.Power, 61006));
            Check("損管：同爐維修、控爐、換棒共用供電目標，不把另一座反應爐算進來",
                controls.Kind == GoalKind.Power && Same(controls, rod) && Same(power, rod) && controls.Role != rod.Role &&
                !Same(controls, Dispatch.DamageGoal(new WorkKey(WorkKind.Fuel, 61007))));
            Check("損管：電路、電池、一般維修與供氧分辨實際設備，缺目標不擴大成全船",
                Dispatch.DamageGoal(new WorkKey(WorkKind.Job, 61008, (int)ErrandSource.PowerRepair)).Target == 61008 &&
                Dispatch.DamageGoal(new WorkKey(WorkKind.Job, 61009, (int)ErrandSource.BatteryCharge)).Kind == GoalKind.Battery &&
                Dispatch.DamageGoal(Duty(Dispatch.Duty.Device, 61010)).Kind == GoalKind.Repair &&
                Dispatch.DamageGoal(Duty(Dispatch.Duty.Air, 61011)).Target == 61011 &&
                Dispatch.DamageGoal(new WorkKey(WorkKind.Fuel, 0)).Kind == GoalKind.None &&
                Dispatch.DamageGoal(new WorkKey(WorkKind.Treat, 61012)).Kind == GoalKind.None);
            DamageHandoffChecks();
        }

        /// <summary>Use unattached objectives. No order, crew AI setting, live lease, door or reactor is changed.</summary>
        private static void DamageHandoffChecks()
        {
            var bot = Character.CharacterList.FirstOrDefault(c => Config.IsManagedBot(c) && c.AIController is HumanAIController);
            if (bot?.AIController is not HumanAIController ai) { Log("損管交接：無可用船員，略過操作目標檢查"); return; }
            var manager = ai.ObjectiveManager;
            var door = Door.DoorList.FirstOrDefault(d => d?.Item != null && !d.Item.Removed && d.Item.Submarine == Submarine.MainSub && d.IsClosed);
            if (door != null)
            {
                bool isolated = false;
                var open = new AIObjectiveDoor(bot, door, null, manager, stillNeeded: () => !isolated, open: true);
                bool first = open.MayReopen();
                isolated = true;
                Check("損管：重開已允許，按鈕前又須隔水就停止，原門保持關閉", first && !open.MayReopen() && door.IsClosed);
            }
            else { Log("損管交接：無關閉的門，略過按鈕檢查"); }
            var reactor = ShipFacts.Reactors.FirstOrDefault(r => r.Item != null && !r.Item.Removed);
            if (reactor == null) { Log("損管交接：無反應爐，略過反應爐檢查"); return; }
            var old = new AIObjectiveReactorOwner(reactor, bot, manager, Bands.ReactorPowerUp);
            var next = new AIObjectiveReactorOwner(reactor, bot, manager, Bands.ReactorCool);
            var ended = new BoardLease { Key = new WorkKey(WorkKind.Fuel, reactor.Item.ID), Bot = bot, Objective = old, Live = true };
            ReactorFuel.RetireControls(ended, next);
            bool live = !old.Abandon;
            ended.Live = false;
            ReactorFuel.RetireControls(ended, old);
            Check("反應爐：有效租約與新任沿用的同一個操作目標都不能誤撤", live && !old.Abandon);
            ReactorFuel.RetireControls(ended, next);
            ReactorFuel.RetireControls(ended, next);
            Check("反應爐：前任延遲交接僅撤掉自己已結束的操作，重送也不影響接班人", old.Abandon && !next.Abandon);
        }
    }
}
