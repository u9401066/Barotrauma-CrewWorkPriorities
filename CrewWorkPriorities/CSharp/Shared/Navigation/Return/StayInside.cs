using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.0.1 (&lt;CombatFixes stayinside&gt;): nobody walks out into an enemy sub's line of fire. On 12-17 an enemy-sub
    /// mission's coilgun shot two crew dead outside the hull: vanilla's find safety lets a suited bot path through the
    /// water (AIObjectiveFindSafety: AllowGoingOutside when protected from pressure), so welders hit through a breach left
    /// the hull to reach a "safe" room. While a fire window is open (<see cref="Refresh"/>: an armed hostile craft the crew
    /// knows of within stayrange of our hull, or a hit on one of us lately from someone aboard another craft), a managed
    /// bot at home that isn't exempt (<see cref="Exempt"/>) may not step onto a path node outside the hull, and one already
    /// out is brought in (<see cref="Stranded.SendHome"/>). Outside welding waits too (<see cref="WeldReach.HostileNear"/>).
    /// </summary>
    internal static partial class StayInside
    {
        internal static Module Register() => new Module("敵船開火不出艙")
        {
            Tick = Tick,
            Reset = Reset,
            Patches = p =>
            {
                // 2.22.2 M4: the outside-step refusal runs first inside SuitRun.PathCostPostfix (one GetNodePenalty postfix).
                // 2.22.0.2 (stayholes): a held welder doesn't swim out through the breach it welds (StayInside.Breach.cs).
                p.Patch(typeof(RepairTool), nameof(RepairTool.CrewAIOperate), typeof(StayInside), postfix: nameof(WeldPostfix));
            }
        };

        /// <summary>The area tag of this module's journal lines.</summary>
        private const string Tag = "不出艙";
        /// <summary>Seconds between two looks at the craft and the hits.</summary>
        private const double CheckInterval = 1.0;
        /// <summary>Seconds before the same bot is called in again.</summary>
        private const double CallAgain = 15.0;

        /// <summary>The fire window is open (see <see cref="Refresh"/>).</summary>
        private static bool open;
        /// <summary>When the window was last confirmed (the craft in range, or a hit from it).</summary>
        private static double lastSign = double.NegativeInfinity;
        /// <summary>When the window opened.</summary>
        private static double openedAt;
        /// <summary>The last reason, in words ("敵船 X 有砲塔，在 80 公尺內").</summary>
        private static string why;
        private static double nextCheck;
        /// <summary>Bots called in since the window opened (for its closing line).</summary>
        private static int calledIn;
        /// <summary>Bots whose path outside was refused since the window opened (for its closing line).</summary>
        private static readonly HashSet<Character> refused = new HashSet<Character>();
        /// <summary>The bots kept in: managed, at home, not exempt, while the window is open.</summary>
        private static readonly HashSet<Character> held = new HashSet<Character>();
        /// <summary>When each bot was last called in.</summary>
        private static readonly Dictionary<Character, double> called = new Dictionary<Character, double>();
        /// <summary>The turrets of each hostile craft seen this round (looked up once per craft).</summary>
        private static readonly Dictionary<Submarine, List<Item>> turrets = new Dictionary<Submarine, List<Item>>();
        /// <summary>The exemption each held-or-not bot was last noted with (one journal line per change).</summary>
        private static readonly Dictionary<Character, string> exemptNoted = new Dictionary<Character, string>();

        /// <summary>A new round: the window shut, nobody held.</summary>
        public static void Reset()
        {
            open = false;
            lastSign = double.NegativeInfinity;
            why = null;
            nextCheck = 0;
            calledIn = 0;
            refused.Clear();
            held.Clear();
            called.Clear();
            turrets.Clear();
            exemptNoted.Clear();
            turnedBack.Clear();
        }

        /// <summary>Why nobody goes outside now (null: the window is shut or the fix is off). Outside welding asks it.</summary>
        internal static string Holds => open && Fixes.StayInside.On ? $"敵船在開火範圍內（{why}）" : null;

        /// <summary>Per bot from the heartbeat: the window looked at (once a second), the bot held in, and called in if it is out.</summary>
        private static void Tick(AIObjectiveManager manager, Character bot)
        {
            if (!Config.IsAuthority || !Config.Enabled) { return; }
            double now = Timing.TotalTime;
            Refresh(now);
            if (!open || bot == null || !Config.IsManagedBot(bot) || bot.IsIncapacitated || (bot.Submarine != null && !HomeScope.IsHome(bot.Submarine)))
            {
                held.Remove(bot);
                return;
            }
            string exempt = Exempt(manager, bot);
            if (exempt != null)
            {
                held.Remove(bot);
                if (!exemptNoted.TryGetValue(bot, out string last) || last != exempt)
                {
                    exemptNoted[bot] = exempt;
                    Journal.Note(Tag, $"{bot.Name} 可以出艙：{exempt}（救命或命令的例外）");
                }
                return;
            }
            exemptNoted.Remove(bot);
            held.Add(bot);
            if (bot.CurrentHull == null && bot.Submarine == null)
            {
                CallIn(manager, bot, now);
                return;
            }
            // A way out planned before the window opened is planned again (now without the outside).
            if (bot.CurrentHull != null && bot.AIController is HumanAIController ai && ai.PathSteering?.CurrentPath is SteeringPath path &&
                path.HasOutdoorsNodes && !path.Finished)
            {
                ai.PathSteering.ResetPath();
            }
        }

        /// <summary>
        /// The window: open while an armed hostile craft the crew knows of (<see cref="Gunnery.HostileCraftNear"/>, a turret
        /// that still works) is within stayrange of our hull, or one of us was hit lately by someone aboard another craft
        /// that isn't ours; it stays open stayhold seconds after the last such sign. Opening and closing are journalled.
        /// </summary>
        private static void Refresh(double now)
        {
            if (now < nextCheck) { return; }
            nextCheck = now + CheckInterval;
            string sign = null;
            if (Fixes.StayInside.On && Submarine.MainSub != null)
            {
                float range = Fixes.StayRange.Value;
                var craft = Gunnery.HostileCraftNear(range * 100f, out bool docked);
                if (craft != null && Armed(craft)) { sign = $"{CraftName(craft)} 有砲塔，{(docked ? "靠在船上" : $"在 {range:0} 公尺內")}"; }
                else if (ShotFromCraft(now, out var shooter, out var from)) { sign = $"{shooter.Name} 從 {CraftName(from)} 打中船員"; }
            }
            bool was = open;
            if (sign != null)
            {
                lastSign = now;
                why = sign;
            }
            open = sign != null || (open && Fixes.StayInside.On && now - lastSign < Fixes.StayHold.Value);
            if (open && !was)
            {
                openedAt = now;
                calledIn = 0;
                refused.Clear();
                turnedBack.Clear();
                Journal.Note(Tag, $"{why} → 非救命的工作不出艙，在船外的人回船內（stayinside）", always: true);
                ShipEvents.Publish(ShipEventKind.StayWindow, 0, 0, 1f);
            }
            else if (!open && was)
            {
                Journal.Note(Tag, $"敵船 {Fixes.StayHold.Value:0} 秒沒有動靜 → 解除（開了 {now - openedAt:0} 秒；擋下 {refused.Count} 人的出艙路線、叫回 {calledIn} 人）", always: true);
                held.Clear();
                exemptNoted.Clear();
                ShipEvents.Publish(ShipEventKind.StayWindow, 0, 0, 0f);
            }
        }

        /// <summary>
        /// Why this bot may still go out (null: it may not): the crew's own reinforcement for someone down or swarmed out there
        /// (2.22.0.2: named as such; 2.22.0.1 called it a player's order, since it counts as one for being busy), a player's
        /// order, an outside rescue, cutting its way in. 2.22.2 (C21): a Boarding or Extract holder's sortie only once its enemy
        /// vessel's incident is Contained or later (<see cref="BoardSortieMayGo"/>); before that it is held like anyone. 2.22.5
        /// review: a water holder out there dragging its downed charge home (Boarding.Water.Rescuing).
        /// </summary>
        private static string Exempt(AIObjectiveManager manager, Character bot)
        {
            bool board = false;
            if (Escort.BoardSortieOf(bot) is AIObjectiveEscort boarding)
            {
                if (BoardSortieMayGo(boarding.Charge)) { return $"登艦／拖出 {boarding.Charge?.Name ?? "敵船上的人"}（敵船已壓制）"; }
                // 2.22.5 review (water-2): a water sortie already out dragging its downed charge home, as 2.22.4 spared the
                // crew's own reinforcement (calling it in would drop him in the water).
                if (Boarding.Water.Rescuing(bot, boarding.Charge)) { return $"船外支援 {boarding.Charge.Name}（拖倒下的人回船）"; }
                board = true;
            }
            else if (Escort.AutoOf(bot) is { OnStandby: false } sortie) { return $"增援 {sortie.Charge?.Name ?? "船外的人"}（船員自己派的，救倒下或被圍的人）"; }
            // 2.22.2 review (combat-5): a held board sortie is not a player's order (HasActiveOrders counts the crew's own
            // sortie as busy, which let every board sortie through and named it a player's order).
            if (board ? Escort.HasPlayerOrders(manager) : Escort.HasActiveOrders(manager)) { return "玩家的命令"; }
            if (OutsideRescue.IsRescuer(bot)) { return "出艙救倒下的人"; }
            if (SelfRescue.IsBreaching(bot)) { return "從外面切開進來"; }
            return null;
        }

        /// <summary>
        /// 2.22.2 (ADDENDUM §13 C21, §19.4): the enemy vessel <paramref name="charge"/> is on or at has its incident Contained,
        /// Recovered or Closed (no turret of it able to fire for &lt;IncidentFixes silentafter&gt; s). Working, or no incident: no.
        /// </summary>
        internal static bool BoardSortieMayGo(Character charge)
        {
            var vessel = Sides.VesselOf(charge);
            return vessel != null && IncidentBook.State(IncidentKind.EnemyVessel, vessel.ID) is IncidentState.Contained or IncidentState.Recovered or IncidentState.Closed;
        }

        /// <summary>A bot out in the water: back aboard now (above its work, below a fight), said on the radio.</summary>
        private static void CallIn(AIObjectiveManager manager, Character bot, double now)
        {
            if (called.TryGetValue(bot, out double at) && now - at < CallAgain) { return; }
            called[bot] = now;
            if (Stranded.SendHome(manager, bot, $"在船外，{why}（stayinside）", Lines.Get("ship.stayinside.back", "敵船在開火，我先回船內！")))
            {
                calledIn++;
            }
        }

        /// <summary>The craft carries a turret that still works (looked up once per craft and round).</summary>
        private static bool Armed(Submarine craft)
        {
            if (!turrets.TryGetValue(craft, out var list))
            {
                list = Item.ItemList.Where(i => i.Submarine == craft && i.GetComponent<Turret>() != null).ToList();
                if (turrets.Count > 32) { turrets.Clear(); }
                turrets[craft] = list;
            }
            return list.Any(i => !i.Removed && i.Condition > 0f);
        }

        /// <summary>One of us was hit within stayhold seconds by someone aboard a craft that isn't ours (a turret's gunner, a rifleman at a hatch).</summary>
        private static bool ShotFromCraft(double now, out Character shooter, out Submarine from)
        {
            shooter = null;
            from = null;
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || !Sides.IsCrew(c)) { continue; }
                if (!InjuryLog.LastHostileHitBy(c, out var attacker, out double at) || now - at > Fixes.StayHold.Value) { continue; }
                var sub = attacker?.Submarine;
                if (sub == null || WorldState.IsCrewSub(sub) || HomeScope.IsHome(sub) || !attacker.IsHuman) { continue; }
                shooter = attacker;
                from = sub;
                return true;
            }
            return false;
        }

        /// <summary>The craft's name for the journal.</summary>
        private static string CraftName(Submarine sub) => $"敵船 {sub?.Info?.Name ?? "?"}";

        /// <summary>
        /// IndoorsSteeringManager.GetNodePenalty: a held bot inside a room may not take a step onto a node outside the hull
        /// (no way there: the go-to finds an inside way or none). A bot already out is never held back this way. Not while the
        /// path cache asks (PathCache.Querying: nothing refused, nothing remembered). 2.22.2 M4: called by SuitRun.PathCostPostfix (first).
        /// </summary>
        internal static void NodePenaltyPostfix(IndoorsSteeringManager __instance, PathNode nextNode, ref float? __result)
        {
            // 2.22.2 review fix: the path cache asks for the physical route (its representative may be held right now); who
            // may take an outside leg is decided per bot (HazardMap's BarredOutside, Boarding.Way's C21 rule) and here at walk time.
            if (!__result.HasValue || held.Count == 0 || PathCache.Querying) { return; }
            try
            {
                var waypoint = nextNode?.Waypoint;
                if (waypoint == null || waypoint.CurrentHull != null) { return; }
                var c = __instance.character;
                if (c == null || c.CurrentHull == null || !held.Contains(c)) { return; }
                __result = null;
                if (refused.Count < 64) { refused.Add(c); }
            }
            catch (Exception e) { ModLog.Error("StayInside.NodePenalty", e); }
        }
    }
}
