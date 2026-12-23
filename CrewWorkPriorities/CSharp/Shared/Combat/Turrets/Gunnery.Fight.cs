using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Moving a gunner (every move the gunnery makes goes through <see cref="Move"/>, so it is held and counted) and the
    /// fight's summary line (2.20.7): how often gunners were moved, and how long from the first sighting until someone sat
    /// at a turret that can aim at the lead threat. Last night's logs needed an hour of reading to find that one bot was
    /// reassigned 19 times in 8 minutes; this line shows it at once.
    /// </summary>
    internal static partial class Gunnery
    {
        /// <summary>The fight in progress: since when (first sighting), how it was seen, when a covering turret was first manned (NaN: not yet).</summary>
        private static ref double fightFrom => ref Mine.fightFrom;
        private static ref double fightReady => ref Mine.fightReady;
        private static ref double fightCalm => ref Mine.fightCalm;
        private static ref string fightHow => ref Mine.fightHow;
        /// <summary>Gunners moved from one turret to another this fight, and bots put at a turret.</summary>
        private static ref int fightMoves => ref Mine.fightMoves;
        private static ref int fightSeated => ref Mine.fightSeated;
        private static Dictionary<Character, int> fightMovesBy => Mine.fightMovesBy;

        private static void ResetPlan()
        {
            fightFrom = fightReady = fightCalm = double.NaN;
            fightHow = null;
            fightMoves = fightSeated = 0;
            fightMovesBy.Clear();
            ResetSector();
            planGuns = new List<Gun>();
            planBots = new List<Character>();
            planGunViews = new List<PlanGun>();
            planHands = new List<PlanHand>();
            planSeats = 0;
            planResult = System.Array.Empty<int>();
        }

        /// <summary>
        /// Points the bot's turret task at another turret and remembers when (the hold); counted for the fight. The one
        /// way the 2.20.7 gunnery moves a gunner.
        /// </summary>
        private static bool Move(Character bot, AIObjectiveOperateItem old, Gun to, OrderPrefab prefab, double now)
        {
            if (!Retarget(bot, old, to, prefab)) { return false; }
            lastMove[bot] = now;
            if (!double.IsNaN(fightFrom))
            {
                fightMoves++;
                fightMovesBy[bot] = (fightMovesBy.TryGetValue(bot, out int n) ? n : 0) + 1;
            }
            return true;
        }

        /// <summary>A bot was put at a turret (a new post, a second gunner): held like a move (plan="true"), counted apart.</summary>
        private static void Drafted(Character bot, double now)
        {
            if (Settings.Plan) { lastMove[bot] = now; }
            if (!double.IsNaN(fightFrom)) { fightSeated++; }
        }

        /// <summary>
        /// Held at its turret: seated there, or moved there within <see cref="Settings.PlanHold"/> seconds, while the plan
        /// still wants that turret manned (<paramref name="useful"/>: hot, or wanted while no hot turret is unmanned, or a
        /// post's turret that was so less than ColdTime ago). A turret with only a far hostile somewhere in its arc never
        /// pins its gunner (seated there, it used to keep the seat while a hot turret went unmanned). A held gunner is never
        /// moved to another turret; it may still be stood down when fewer posts are wanted.
        /// </summary>
        private static bool Held(Character bot, Gun gun, bool useful, double now) =>
            gun != null && useful && (bot.IsAnySelectedItem(gun.Controller.Item) || (lastMove.TryGetValue(bot, out double t) && now - t < Settings.PlanHold));

        /// <summary>Some known hostile is in the turret's arc (at any distance), or it can aim at the lead threat.</summary>
        private static bool Aims(Gun g) => g.Facing > 0f || g.Threat > 0f || CoversLead(g, 0f);

        /// <summary>
        /// Starts a fight on the first known contact (or battle stations), notes when a turret that can aim at the lead
        /// threat first has someone at it, and after <see cref="CalmReset"/> seconds of calm logs the summary.
        /// </summary>
        private static void FightStats(Submarine mainSub, bool stations, double now)
        {
            if (lead != null || stations)
            {
                fightCalm = double.NaN;
                if (double.IsNaN(fightFrom))
                {
                    var seen = lead != null && contacts.TryGetValue(lead, out var c) ? c : null;
                    fightFrom = seen != null && !double.IsNaN(seen.First) && seen.First <= now ? seen.First : now;
                    fightHow = seen?.FirstHow ?? (WorldState.InCombat ? "戰鬥" : "戒備");
                    fightReady = double.NaN;
                    fightMoves = fightSeated = 0;
                    fightMovesBy.Clear();
                }
                if (double.IsNaN(fightReady) && lead != null && guns.Any(g => Seated(g) != null && CoversLead(g, 0f))) { fightReady = now; }
                return;
            }
            if (double.IsNaN(fightFrom)) { return; }
            if (double.IsNaN(fightCalm))
            {
                fightCalm = now;
                return;
            }
            // R20 hold: the fight report waits CalmReset of calm
            if (now - fightCalm < CalmReset) { return; }
            string who = fightMovesBy.Count == 0 ? "" : $"（{string.Join("、", fightMovesBy.OrderByDescending(p => p.Value).Select(p => $"{p.Key.Name} {p.Value}"))}）";
            string ready = double.IsNaN(fightReady) ? "一直沒有人坐到打得到的砲塔" : $"第一座打得到的砲塔有人坐好 {System.Math.Max(0.0, fightReady - fightFrom):0} 秒";
            Log($"[CWP 射界] 本場改派 {fightMoves} 次{who}、派上砲 {fightSeated} 人次；{fightHow}發現→{ready}（本場 {fightCalm - fightFrom:0} 秒）", Color.LightBlue);
            fightFrom = fightReady = fightCalm = double.NaN;
            fightMovesBy.Clear();
        }
    }
}
