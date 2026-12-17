// 2.22.0 P4: the live check's group "船況修正" (LiveCheck): one line per 2.22.0 switch on this round's real state, read-only,
// failing only when something is wrong (cwp_board check prints only the failures).
using Barotrauma;
using Barotrauma.Items.Components;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The 2.22.0 ship fixes in this round: the seal guard's two buoyancy decisions agree and defer no ballast room while the
    /// sub sinks too heavy (A1); an ascend holds only while nobody human steers and the helm really points up, and the main
    /// helm can drive a pump (A2); the air and pressure items said are rooms the crew had seen, and an air need on a broken
    /// generator becomes damage control's air threat (A4); the casualty machine is valid and nobody flipped back to the
    /// medic right after "傷勢穩定了" (傷兵狀態機). Nothing to check: no line.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The group "船況修正" (read-only; only failures print).</summary>
        private static void ShipSmoke()
        {
            double now = Timing.TotalTime;
            BallastSinkingCheck(now);
            AscendCheck(now);
            AscendWiringCheck();
            AirAlertCheck();
            AirNeedCheck(now);
            CasualtyMachineCheck();
        }

        /// <summary>
        /// A1: in a second the sub sinks too heavy (the rooms' own reading, at most 2 s old), the buoyancy counts as at risk
        /// and no ballast room with known breaches waits; damage control's start, read in the same second, saw the same.
        /// </summary>
        private static void BallastSinkingCheck(double now)
        {
            if (!Fixes.BallastSinking.On || !SealGuard.On) { return; }
            var rooms = SealGuard.RoomsRead;
            var start = SealGuard.StartRead;
            if (!rooms.Sinking || now - rooms.At > 2.0) { return; }
            var deferred = SealGuard.Rooms.Where(r => r.Ballast && r.Deferred).Select(r => Storage.HullName(r.Hull)).ToList();
            bool sameSecond = System.Math.Abs(start.At - rooms.At) < 1.0;
            bool ok = rooms.AtRisk && deferred.Count == 0 && (!sameSecond || (start.Sinking && start.AtRisk));
            Check("A1 已過重下沉時壓載不延後", ok,
                $"壓壞時鐘 {DamageControl.Seconds(DamageControl.CrushClock)}；房間判定 {(rooms.AtRisk ? "有危險" : "沒危險")}；" +
                $"損管啟動判定 {(sameSecond ? start.AtRisk ? "有危險" : "沒危險" : "不同秒")}；延後的壓載艙：{(deferred.Count > 0 ? string.Join("、", deferred.Take(4)) : "無")}");
        }

        /// <summary>
        /// A2: while the ascend holds the helm, no human player has it selected (read from the players, not PlayerTouch), no
        /// available bot of our crew is under a steer order (another crew's, a pirate's, doesn't count; neither does one out
        /// cold), the sub sinks too heavy (or stopped less than its settle time plus 3 s ago), the last write passed Actuate.May,
        /// and the terminal really keeps a position above the sub with its autopilot. With the domains registered, the stage ran.
        /// </summary>
        private static void AscendCheck(double now)
        {
            if (!Fixes.Ascend.On) { return; }
            var st = HelmWatch.AscendState;
            if (DomainHost.All.Count > 0 && now - DomainHost.LastTick < 3.0)
            {
                Check("A2 上浮：全船領域每秒有呼叫", now - st.StageAt < 3.0, $"上次 {now - st.StageAt:0.0} 秒前");
            }
            if (!st.On || st.Helm?.Item == null) { return; }
            var item = st.Helm.Item;
            var player = Character.CharacterList.FirstOrDefault(c => c.IsPlayer && c.IsHuman && !c.IsDead && !c.Removed &&
                (Selects(c.SelectedItem, item) || Selects(c.SelectedSecondaryItem, item)));
            var ordered = Character.CharacterList.FirstOrDefault(c => c.IsBot && c.OnOurTeam() && WorldState.IsAvailable(c) && c.AIController is HumanAIController ai &&
                ai.ObjectiveManager.CurrentOrders.Any(o => o?.Objective is AIObjectiveOperateItem op && op.Component is Steering));
            double settle = HelmWatch.AscendSettleFor(DamageControl.BuoyancyClock <= 0f) + 3.0;
            bool sinking = SealGuard.SinkingNow || (!double.IsNaN(st.QuietSince) && now - st.QuietSince < settle);
            var sub = st.Helm.ControlledSub ?? item.Submarine;
            bool up = st.Helm.AutoPilot && st.Helm.MaintainPos && st.Helm.PosToMaintain is Microsoft.Xna.Framework.Vector2 pos && sub != null && pos.Y > sub.WorldPosition.Y;
            bool ok = player == null && ordered == null && sinking && st.WroteMay && up;
            Check("A2 上浮：條件與交還", ok,
                $"上浮 {now - st.Since:0} 秒；玩家在駕駛台：{player?.Name ?? "無"}；奉命駕駛：{ordered?.Name ?? "無"}；下沉：{(sinking ? "是" : "否")}；" +
                $"上次寫入 {(st.WroteMay ? "允許" : "不允許")}；自動駕駛往上：{(up ? "是" : "否")}");
        }

        /// <summary>This selected item is the helm or a terminal linked to it.</summary>
        private static bool Selects(Item selected, Item helm) => selected != null && (selected == helm || helm.linkedTo.Contains(selected));

        /// <summary>A2's vanilla prerequisite on this sub: the main helm's velocity_y_out reaches at least one pump.</summary>
        private static void AscendWiringCheck()
        {
            if (!Fixes.Ascend.On || Submarine.MainSub == null || Level.Loaded == null) { return; }
            var helm = HelmWatch.MainHelm();
            if (helm == null) { return; }
            Check("A2 上浮：駕駛台的 velocity_y_out 接到泵浦", HelmWatch.WiredToPumps(helm),
                $"{Submarine.MainSub.Info?.Name ?? "主船"} 的 {helm.Item.Name} 沒有接到任何泵浦：這艘船上浮不會動");
        }

        /// <summary>A4 airalert: every air and pressure item said this round was a room the crew knew (seen recently, someone in or next to it, or a known breach into it).</summary>
        private static void AirAlertCheck()
        {
            if (!Fixes.AirAlert.On || SubAlert.AirItems.Count == 0) { return; }
            var unseen = SubAlert.AirItems.Where(i => !i.Seen).Select(i => i.Text).Distinct().ToList();
            Check("A4 空氣和水壓通報只報知道的房間", unseen.Count == 0,
                $"{SubAlert.AirItems.Count} 項；沒人見過的房間：{(unseen.Count > 0 ? string.Join("、", unseen.Take(4)) : "無")}");
        }

        /// <summary>
        /// A4 airneed: a repair need raised in the last second on a generator that is still broken became damage control's air
        /// threat on that generator once damage control runs (two paths: the need from the item scan, the threat from
        /// Item.RepairableItems).
        /// </summary>
        private static void AirNeedCheck(double now)
        {
            if (!Fixes.AirNeed.On) { return; }
            var last = Dispatch.AirNeedLast;
            if (last.Generator == null || last.Kind != RemedyKind.Repair || now - last.At > 1.5 || !DamageControl.Active) { return; }
            if (last.Generator.Removed || !last.Generator.Repairables.Any(r => r.IsBelowRepairThreshold)) { return; }
            bool threat = DamageControl.Threats.Any(t => t.Kind == DamageControl.ThreatKind.Air && t.Item == last.Generator);
            Check("A4 製氧機的空氣需求成了損管的空氣威脅", threat, $"{last.Generator.Name}：損管已啟動，威脅清單裡沒有它");
        }

        /// <summary>The casualty machine: its spec is valid, and no bot went Settling → OnDuty → Retreating within casualtysettle seconds.</summary>
        private static void CasualtyMachineCheck()
        {
            if (!Fixes.CasualtyMachine.On) { return; }
            string problem = Casualty.MachineProblem;
            bool ok = problem == null && Casualty.Flips == 0;
            Check("傷兵狀態機合法，而且沒有一秒內來回", ok,
                problem != null ? $"規格不成立：{problem}" : $"來回 {Casualty.Flips} 次（{Casualty.FlipSample}）；在跑 {Casualty.MachineRuns} 個");
        }
    }
}
