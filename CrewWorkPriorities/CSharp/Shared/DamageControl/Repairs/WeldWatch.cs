using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 焊補進度 (weld progress). Vanilla's leak fixing can stand at a breach for good without closing it: out of the
    /// welder's reach but within twice it, its go-to ends the path below the gap and keeps counting as on its way, and the
    /// fix gives up only beyond twice the reach (AIObjectiveFixLeak.Act); a door stuck shut over 90 % between the tool and
    /// the gap stops the weld before the tool's 5 s give-up (RepairTool.CrewAIOperate). Live run 128 (breachorder fire): two
    /// bots stood 31 s and 53 s at the last breach without closing it. A managed bot within twice its reach whose gap hasn't
    /// got smaller for <see cref="Stall"/> seconds puts it down and says why (an order only gets the line); vanilla then
    /// ignores the gap until it next reselects the job, so the give-up is counted here (TaskSpawner.LeakGivenUp): the bot
    /// tries once more and is held off it after two (live run 135: outside damage control nothing counted, and each bot
    /// in turn stood under the same hole). 2.20.1: "within reach" is measured by vanilla's own number (twice 186 px for
    /// the welding tool), whatever <see cref="WeldReach"/> tells the bot; a gap beyond the beam, or welded under the
    /// longer reach without getting smaller, isn't counted per bot any more but judged there for the whole crew at once
    /// (2.20.0 held it after two finds, for three minutes: in play the bots came back to the same three holes 34 times).
    /// </summary>
    internal static class WeldWatch
    {
        internal static Module Register() => new Module("焊補進度") { Tick = Update, Reset = Reset };

        /// <summary>Seconds within twice the reach without the gap getting smaller.</summary>
        internal const double Stall = 15.0;
        private sealed class State
        {
            public Gap Gap;
            public double Since = double.NaN;
            public float Best;
        }

        private static readonly Dictionary<Character, State> states = new Dictionary<Character, State>();
        private static readonly Dictionary<Gap, int> byGap = new Dictionary<Gap, int>();

        /// <summary>Welds put down for no progress this round (for cwp_status and the test harness).</summary>
        internal static int Stalls { get; private set; }

        public static void Reset()
        {
            states.Clear();
            byGap.Clear();
            Stalls = 0;
        }

        /// <summary>For the test harness: how often a weld on this gap was put down.</summary>
        internal static int StallsAt(Gap gap) => gap != null && byGap.TryGetValue(gap, out int n) ? n : 0;

        /// <summary>The stall clock ran out. Checked by cwp:selftest.</summary>
        internal static bool Stalled(double since, double now, double stall) => !double.IsNaN(since) && now - since >= stall;

        /// <summary>The gap got smaller since the best seen (by at least 0.01 of its opening). Checked by cwp:selftest.</summary>
        internal static bool Progressed(float best, float open) => open <= best - 0.01f;

        private static void Update(AIObjectiveManager manager, Character c)
        {
            if (!Config.Enabled || !Dispatch.Settings.Enabled || !Config.IsAuthority || c.IsIncapacitated || !Config.IsManagedBot(c) || manager.CurrentObjective is not AIObjectiveFixLeaks leaks ||
                leaks.SubObjectives.FirstOrDefault() is not AIObjectiveFixLeak fix || fix.Leak == null || fix.getWeldingTool != null || fix.refuelObjective != null ||
                WeldReach.LeakTool(c) is not RepairTool tool)
            {
                states.Remove(c);
                return;
            }
            var gap = fix.Leak;
            double now = Timing.TotalTime;
            if (!states.TryGetValue(c, out var s) || s.Gap != gap) { states[c] = s = new State { Gap = gap, Best = gap.Open }; }
            float reach = WeldReach.VanillaReach(tool, c), limit = WeldReach.LimitFor(tool, c, gap);
            float d = Vector2.Distance(gap.WorldPosition, c.AnimController.AimSourceWorldPos);
            // Only within vanilla's own give-up distance: farther out the go-to is still on its way.
            if (d > 2f * reach)
            {
                s.Since = double.NaN;
                s.Best = gap.Open;
                return;
            }
            if (double.IsNaN(s.Since) || Progressed(s.Best, gap.Open))
            {
                s.Since = now;
                s.Best = Math.Min(s.Best, gap.Open);
                return;
            }
            if (!Stalled(s.Since, now, Stall)) { return; }
            s.Since = now;
            Stalls++;
            byGap[gap] = StallsAt(gap) + 1;
            bool ordered = manager.IsOrder(leaks) || manager.CurrentOrders.Any(o => o.Objective is AIObjectiveFixLeaks);
            var hull = gap.linkedTo.OfType<Hull>().FirstOrDefault();
            string room = Storage.HullName(hull);
            float height = hull == null ? 0f : gap.WorldPosition.Y - (hull.WorldRect.Y - hull.WorldRect.Height);
            // Beyond the beam from where the path ends, or the beam on it for nothing (not a weld that is blocked): the next
            // welder's reach is the same, so the weld reach judges it for everyone (and says so on the radio).
            bool wasHeld = WeldReach.Holds(gap);
            bool forAll = wasHeld || WeldReach.Stalled(c, fix, tool, d, ordered);
            bool held = !ordered && !forAll && TaskSpawner.LeakGivenUp(c, gap);
            DebugConsole.NewMessage($"[CWP 損管] {c.Name}：{room} 的破洞焊了 {Stall:0} 秒沒進展（開口 {gap.Open:0.00}、距離 {d:0}px／光束可及 {limit:0}px、原版判定 {reach:0}px、離地板 {height:0}px、" +
                $"{(gap.IsHorizontal ? "牆上" : "地板或天花板")}、正在 {Doing(c, fix)}、焊槍到破洞之間先碰到 {FirstBody(tool, gap)}）→ " +
                (ordered ? "有命令，照做" : forAll ? $"搆不到 → 全船擱置（{WeldReach.Label(WeldReach.Of(gap)?.Method ?? WeldReach.Method.None)}）" : held ? "第二次了 → 3 分鐘內不再派他去" : "先放下"), Color.Orange);
            if (ordered) { return; }
            fix.Abandon = true;
            states.Remove(c);
            if (!forAll) { Speech.Say(c, Talk.Help, Topic.Damage, $"{room}的破洞我焊不到，先做別的，誰能過去補一下？", $"cwpweld{hull?.ID}", 120f, crew: true); }
        }

        /// <summary>
        /// The gap is farther than the beam gets to (<see cref="WeldReach.Limit"/>) and it isn't welding (its path ended short
        /// of it): out of reach for anyone with the same tool, not a weld something blocks. Checked by cwp:selftest.
        /// </summary>
        internal static bool OutOfReach(float distance, float limit, bool welding) => !welding && distance >= limit;

        /// <summary>What the fix is doing: walking (its path finished, unreachable, or still going), or welding.</summary>
        private static string Doing(Character c, AIObjectiveFixLeak fix)
        {
            if (fix.operateObjective != null) { return "焊"; }
            if (fix.gotoObjective == null) { return "等"; }
            var path = (c.AIController as HumanAIController)?.PathSteering?.CurrentPath;
            return path == null ? "走過去：沒有路徑" : path.Unreachable ? "走過去：走不到" : path.Finished ? "走過去：路徑走完" : "走過去：走中";
        }

        /// <summary>The first thing between the welder and the gap (as RepairTool.CrewAIOperate looks): the gap's own wall, another wall, a door and how stuck it is.</summary>
        private static string FirstBody(RepairTool tool, Gap gap)
        {
            var hit = Submarine.PickBody(tool.Item.SimPosition, gap.SimPosition, null, Physics.CollisionWall, ignoreSensors: true, null, allowInsideFixture: true);
            return hit?.UserData switch
            {
                Structure wall => wall == gap.ConnectedWall ? "破洞所在的牆" : $"別的牆（{wall.Name}）",
                Item item => item.GetComponent<Door>() is Door door ? $"{item.Name}（卡住 {door.Stuck:0}%）" : item.Name,
                null => "沒有",
                _ => "別的東西"
            };
        }

        /// <summary>For cwp_status.</summary>
        internal static string Summary() => $"焊補進度：沒進展放下 {Stalls} 次";
    }
}
