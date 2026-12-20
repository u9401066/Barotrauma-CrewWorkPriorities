using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// When a miner sets out and when it comes home because of a hostile: aboard it looks at the way out and the spots on
    /// its list, outside at itself (<see cref="Mining.Threat"/>: covered and weak hostiles don't count, cover is asked for);
    /// the first wait is explained on the radio, the same order again makes it go anyway.
    /// </summary>
    internal sealed partial class AIObjectiveHaul
    {
        /// <summary>How often it looks for hostiles (both aboard and outside).</summary>
        private const double LookInterval = 1.0;
        private const string WorkArea = "出口和採集點";
        private double nextLook;
        /// <summary>Who covers which hostile, as last logged (logged again only when it changes).</summary>
        private string coverNote;

        /// <summary>Aboard and about to set out: a hostile out there that nothing covers keeps it in. True: the order was given up.</summary>
        private bool BeforeSettingOut(double now)
        {
            if (wait.Waiting(now) || now < nextLook) { return false; }
            nextLook = now + LookInterval;
            string danger = WorldState.Boarded ? "船上有入侵者" : Mining.Settings.CombatWait && WorldState.InCombat ? "戰鬥中" : null;
            // Looked at even when insisting or boarded: the gunners are asked to cover all the same.
            var enemy = Mining.Threat(character, WorkDistance(), WorkArea, out string why, out string detail, out string covered);
            NoteCover(covered);
            bool fromEnemy = danger == null && enemy != null;
            if (fromEnemy) { danger = why; }
            else { detail = null; }
            if (wait.Insist || danger == null) { return false; }
            switch (wait.Check(danger, now, ThreatWait, MaxThreatWaits))
            {
                case MineWait.Step.GiveUp:
                    Finish($"外面一直不安全（{wait.Reason}），等了 {MaxThreatWaits} 次");
                    return true;
                case MineWait.Step.FirstWait:
                    Tell(fromEnemy ? $"{why}，砲塔掩護不到" : danger, home: false);
                    break;
            }
            Haul.Log(character, $"外面還不安全（{danger}{(detail != null ? $"｜{detail}" : "")}）→ {ThreatWait:0} 秒後再看（第 {wait.Count}/{MaxThreatWaits} 次）");
            return false;
        }

        /// <summary>Out there: an uncovered hostile that matters, close to the miner, sends it home (not when the player insisted).</summary>
        private void LookOutside(double now)
        {
            // R20 instance: this haul's look around
            if (now < nextLook) { return; }
            nextLook = now + LookInterval;
            Vector2 me = character.WorldPosition;
            var enemy = Mining.Threat(character, p => Vector2.Distance(p, me), "我", out string why, out string detail, out string covered);
            NoteCover(covered);
            if (enemy == null || wait.Insist) { return; }
            HeadHome(why, now, danger: true, detail);
        }

        /// <summary>From a hostile's position to where it will be: the way from the exit to the nearest spot, and every spot on its list.</summary>
        private Func<Vector2, float> WorkDistance()
        {
            Vector2 exit = HomeHull()?.WorldPosition ?? character.WorldPosition;
            var spots = queue.Where(i => !i.Removed && Fetchable(i)).Select(i => i.WorldPosition).ToList();
            Vector2 me = character.WorldPosition;
            Vector2 first = spots.Count == 0 ? exit : spots.OrderBy(s => Vector2.DistanceSquared(s, me)).First();
            return p =>
            {
                float d = Mining.SegmentDistance(p, exit, first);
                foreach (var s in spots) { d = Math.Min(d, Vector2.Distance(p, s)); }
                return d;
            };
        }

        private void NoteCover(string covered)
        {
            if (covered == coverNote) { return; }
            coverNote = covered;
            if (covered != null) { Haul.Log(character, $"外面有敵人，不用等：{covered}"); }
        }

        /// <summary>Once per order: what it waits for, that it looks again, and how to make it go anyway.</summary>
        private void Tell(string what, bool home)
        {
            string text = $"{what}，我先{(home ? "回船上" : "在船上")}等，每 {ThreatWait:0} 秒看一次。要我馬上{(home ? "回去採" : "去")}，就再下一次同樣的採礦指令。";
            Speech.Say(character, Talk.Report, Topic.Escort, text, $"cwpminewait{character.ID}", 60f);
        }

        /// <param name="danger">Something out there to wait for; otherwise it goes again as soon as it's ready.</param>
        /// <param name="detail">Why no turret covers it (the log only).</param>
        private void HeadHome(string reason, double now, bool danger, string detail = null)
        {
            goHome = true;
            bool tell = danger && wait.HeadHome(reason, now, ThreatWait);
            Haul.Log(character, $"{reason}{(detail != null ? $"（{detail}）" : "")} → 先回船（帶著 {carried.Count} 件），之後再繼續", Color.Orange);
            if (tell) { Tell($"{reason}，砲塔掩護不到", home: true); }
            else { Speech.Say(character, Talk.Report, Topic.Escort, $"{reason}{(danger ? "，砲塔掩護不到" : "")}，我先回船上。", $"cwpminehome{character.ID}", 60f); }
        }
    }
}
