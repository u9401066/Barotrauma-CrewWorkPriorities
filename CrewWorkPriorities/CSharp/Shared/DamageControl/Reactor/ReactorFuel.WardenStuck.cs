using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The warden's ways out (2.21.0 review): danger (the early swap only with a fuller rod in hand, then 2.20.7), and a
    /// warden that can't do the job (no way to the reactor, a rod it can't take twice, no rod it can stage): the reactor
    /// goes back to the ladder (2.20.7, which may send a bot from another side) and that bot isn't asked again for a while.
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>A warden that couldn't do the job isn't picked again for this many seconds.</summary>
        private const double StuckFor = 60.0;
        /// <summary>Seconds a warden may go without a staged rod while one is needed before it hands the reactor back.</summary>
        private const double NoRodFor = 15.0;

        /// <summary>Bots that couldn't do the warden's job, until when (game seconds).</summary>
        private static readonly Dictionary<Character, double> stuck = new Dictionary<Character, double>();

        /// <summary>The bot couldn't do the warden's job a moment ago (WardenCost: +infinity).</summary>
        private static bool Stuck(Character bot) => bot != null && stuck.TryGetValue(bot, out double until) && Timing.TotalTime < until;

        /// <summary>
        /// Danger arose during the stretch: at the reactor with a fuller rod in hand it swaps now (a peace-time leftover in
        /// the pocket never replaces a rod with more left: 2.20.7 then loads the fullest, IMPL 5.3); released with the
        /// danger's words, 2.20.7 covers the rest.
        /// </summary>
        private static void DangerOut(Warden w, double now)
        {
            var v = w.Watch.View;
            var bot = w.Lease.Bot;
            v.DangerAt = now;
            dangerFallbacks++;
            var o = w.Objective;
            bool better = HandRodOutlasts(w);
            bool swapped = false;
            if (o != null && v.Critical != null && better)
            {
                o.Worn = v.Critical;
                w.DangerSwap = true;
                swapped = o.SwapEarly($"{v.Danger}不留守");
                if (swapped) { SwapDone(w, now); }
                w.DangerSwap = false;
            }
            Note(w.Watch, WardenEvent.Danger, bot, v.Danger);
            if (!swapped)
            {
                Journal.Note(Journal.Fuel, better || v.Critical == null
                    ? $"{Label(w.Watch.Item)}：{v.Danger}不留守 → {bot.Name} 不在爐邊，照一般換棒提早換，打完再燒剩的"
                    : $"{Label(w.Watch.Item)}：{v.Danger}不留守 → {bot.Name} 手上那根沒有爐裡的滿，不換，照一般換棒換最滿的");
            }
            Speech.Say(bot, Talk.Report, Topic.Damage, Lines.Get("fuel.danger", "現在不安全，燃料棒先換滿的，剩的之後再燒。"), $"cwpfueldanger{w.Watch.Item.ID}", 60f, fresh: true);
            PutDown(w);
            Release(w, LeaseEnd.Released, $"{v.Danger}不留守");
        }

        /// <summary>
        /// The objective failed (no way to the reactor, the rod couldn't be taken): the first rod failure stages another
        /// ("另找一根"); no way to the reactor, or a second failure before a swap, hands the reactor back to the ladder
        /// (Fallback) and the bot isn't picked again for <see cref="StuckFor"/> seconds. True: released.
        /// </summary>
        private static bool Failed(Warden w, AIObjectiveFuelWatch o, double now)
        {
            var bot = w.Lease.Bot;
            string failure = o.Failure;
            o.Failure = null;
            w.Failures++;
            // The old pocket rod's claim goes with it (else it stays kept in the pocket while another is staged).
            if (w.Claimed && w.Rod != null) { CarryLedger.Release(bot, w.Rod, WardenOwner); }
            w.Claimed = false;
            if (failure != AIObjectiveFuelWatch.NoWay && w.Failures < 2)
            {
                Journal.Note(Journal.Fuel, $"{bot.Name}：{failure} → 另找一根");
                w.Rod = null;
                return false;
            }
            GiveUp(w, now, w.Failures >= 2 ? $"{failure}（第 {w.Failures} 次）" : failure);
            return true;
        }

        /// <summary>
        /// No rod staged for <see cref="NoRodFor"/> seconds while the reactor needs one (a rod the reactor's reading counts
        /// that this bot can't take, such as one in a crewmate's pocket): the reactor goes back to the ladder. True: released.
        /// </summary>
        private static bool NoRod(Warden w, double now)
        {
            if (w.Rod != null && !w.Rod.Removed)
            {
                w.NoRodSince = double.NaN;
                return false;
            }
            if (double.IsNaN(w.NoRodSince)) { w.NoRodSince = now; }
            if (now - w.NoRodSince < NoRodFor) { return false; } // R20 hold: one warden's no-rod dwell before it gives up
            GiveUp(w, now, "拿不到下一根燃料棒");
            return true;
        }

        /// <summary>The warden can't do the job: logged, not picked again for a while, released to the ladder (2.20.7).</summary>
        private static void GiveUp(Warden w, double now, string why)
        {
            var bot = w.Lease.Bot;
            if (stuck.Count > 32) { stuck.Clear(); }
            stuck[bot] = now + StuckFor;
            Journal.Note(Journal.Fuel, $"{Label(w.Watch.Item)}：{bot.Name} {why} → 不留守了，照一般換棒");
            Release(w, LeaseEnd.Fallback, why);
        }
    }
}
