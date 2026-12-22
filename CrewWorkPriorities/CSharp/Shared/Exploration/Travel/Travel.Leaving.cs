using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Out of a site before going anywhere else.</summary>
    internal static partial class Travel
    {
        /// <summary>The goal is outside the site the bot is in, too far for vanilla to find by itself.</summary>
        private static bool Outside(AIObjectiveGoTo goTo, Character bot)
        {
            var target = goTo.Target;
            if (goTo.Abandon || target == null || target is Gap || !WorldState.IsSite(bot.Submarine)) { return false; }
            var to = target is Character c ? (c.CurrentHull ?? c.AnimController?.CurrentHull)?.Submarine : target.Submarine;
            if (to == bot.Submarine || (to != null && bot.Submarine.IsConnectedTo(to))) { return false; }
            if (to == null && Vector2.DistanceSquared(target.WorldPosition, bot.WorldPosition) < GapSeek * GapSeek) { return false; }
            // Not into the water without a suit: find safety and the gear come first.
            return bot.IsImmuneToPressure || HumanAIController.HasDivingSuit(bot, 0f, requireOxygenTank: false);
        }

        /// <summary>A bot that got to no way out of a site: how often, where, and when it tries again (every go-to of it, not one).</summary>
        private sealed class NoExit
        {
            public int Count;
            public Vector2 At;
            public double Until;
        }

        private static readonly Dictionary<Character, NoExit> noExits = new Dictionary<Character, NoExit>();
        /// <summary>The second failure is said with its reason; from then on each wait is twice the last one, up to this.</summary>
        private const int NoExitSay = 2;
        private const double NoExitLongest = 160.0;
        /// <summary>This far from where it failed (px) it is another try.</summary>
        private const float NoExitMoved = 400f;

        /// <summary>
        /// None of the exits could be got to. The room it wants to go to changes with every try (each go-to had its own 10 s), so
        /// one bot walked the same three exits every 10 s for two minutes and wrote six lines each time (12-22): the wait is the
        /// bot's now, doubles, and the reason is said once.
        /// </summary>
        private static void NoteNoExit(Character bot, Submarine site)
        {
            if (!Settings.OffIsland || bot.Submarine != site) { return; }
            if (!noExits.TryGetValue(bot, out var fail)) { noExits[bot] = fail = new NoExit(); }
            fail.Count++;
            fail.At = bot.WorldPosition;
            double wait = Math.Min(LeaveRetry * Math.Pow(2.0, fail.Count - 1), NoExitLongest);
            fail.Until = Timing.TotalTime + wait;
            if (fail.Count != NoExitSay) { return; }
            string room = Storage.HullName(bot.CurrentHull);
            CrewWorkPriorities.Log.Problem(LogArea.Movement, $"[CWP 路網] {bot.Name} 在{site.Info?.Name}的{room}試了 {fail.Count} 輪，每個出口都走不到：{RouteMend.WhyNoWay(bot)} → " +
                $"{wait:0} 秒後再試，之後越隔越久（最多 {NoExitLongest:0} 秒）", Color.Orange);
            Speech.Say(bot, Talk.Help, Topic.SelfRescue, Lines.Get("ship.stuck.noway", "我在[room]走不出去，找不到路，請回來帶我！", ("room", room)), $"cwpnoway{bot.ID}", 120f, crew: true);
        }

        private static bool LeaveFirst(AIObjectiveGoTo goTo, Character bot)
        {
            if (!Outside(goTo, bot)) { return false; }
            var exit = exits.GetOrCreateValue(goTo);
            double now = Timing.TotalTime;
            bool failed = noExits.TryGetValue(bot, out var fail);
            if (failed && Vector2.DistanceSquared(fail.At, bot.WorldPosition) > NoExitMoved * NoExitMoved)
            {
                noExits.Remove(bot);
                failed = false;
            }
            if (exit.Leave != null && !goTo.SubObjectives.Contains(exit.Leave)) { exit.Leave = null; }
            // R20 instance: one bot's wait after no exit could be got to
            if (exit.Leave != null || now < exit.Retry || (failed && now < fail.Until) || goTo.SubObjectives.Any()) { return false; }
            var site = bot.Submarine;
            string where = goTo.Target is Character c ? c.Name : goTo.Target is Hull h ? Storage.HullName(h) : "目的地";
            goTo.TryAddSubObjective(ref exit.Leave,
                () => new AIObjectiveLeaveSub(bot, goTo.objectiveManager, () => goTo.Target?.WorldPosition ?? bot.WorldPosition,
                    () => Trail.EntryInto(bot, site), $"要去的{where}不在{site.Info?.Name ?? "這裡"}", () => Outside(goTo, bot), again: failed),
                onCompleted: () =>
                {
                    goTo.RemoveSubObjective(ref exit.Leave);
                    noExits.Remove(bot);
                },
                onAbandon: () =>
                {
                    goTo.RemoveSubObjective(ref exit.Leave);
                    exit.Retry = Timing.TotalTime + LeaveRetry;
                    NoteNoExit(bot, site);
                });
            leaves++;
            return exit.Leave != null;
        }

        /// <summary>
        /// Postfix of AIObjectiveGoTo.SeekGaps. A follow takes the nearest opening of any sub that lies towards the one it
        /// follows: out of a wreck with our sub beyond it, that is the opening it just came out of, back in and out again
        /// for minutes. From the water only openings of the sub the goal is in (or docked to it).
        /// </summary>
        public static void SeekGapsPostfix(AIObjectiveGoTo __instance)
        {
            try
            {
                var gap = __instance.TargetGap;
                var bot = __instance.character;
                if (gap?.Submarine == null || !Settings.Leave || !Config.Enabled || !Config.IsAuthority || bot == null || bot.CurrentHull != null || !Config.IsManagedBot(bot)) { return; }
                var to = __instance.Target?.Submarine;
                if (gap.Submarine != to && (to == null || !to.IsConnectedTo(gap.Submarine))) { __instance.TargetGap = null; }
            }
            catch (Exception e) { ModLog.Error("Travel.SeekGaps", e); }
        }
    }
}
