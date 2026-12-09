using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The own care that waits, on the work board (2.21.0, SelfCare kind): while a bot's own wounds wait for its suit, its
    /// fire-team job or its duty, that is an advisory SelfCare task pinned to it (the backlog and cwp_board show it; nobody
    /// is leased or sent), resolved when it treats itself again. With SelfCare on, the vitality from which a bot counts as
    /// well enough to put its care off is its mind's (<see cref="DutyAt"/>: a fearful bot sooner back to its wounds, a tough
    /// one later, within the dial's bounds).
    /// </summary>
    internal static partial class SelfCare
    {
        /// <summary>When each bot's SelfCare task was last published (game seconds).</summary>
        private static readonly Dictionary<Character, double> advised = new Dictionary<Character, double>();

        /// <summary>Well enough to put its own care off: its mind's line with SelfCare on, else <see cref="DutyVitality"/> (2.20.7).</summary>
        internal static float DutyAt(Character c)
        {
            if (!WorkBoard.IsOn(WorkKind.SelfCare)) { return DutyVitality; }
            float shifted = Minds.Shift(c, MindDial.SelfCareAt, DutyVitality);
            return float.IsNaN(shifted) || float.IsInfinity(shifted) ? DutyVitality : shifted;
        }

        /// <summary>The bot's own care waits for <paramref name="why"/> ("suit", "fire", "duty"; null: it doesn't): published at most once a second, resolved when over.</summary>
        private static void Advise(Character c, string why, float ranked, float? ceiling)
        {
            if (c == null) { return; }
            if (why == null)
            {
                if (advised.Remove(c))
                {
                    try { WorkFeed.Resolve(new WorkKey(WorkKind.SelfCare, c.ID), WorkOutcome.Done, "回頭處理自己的傷"); }
                    catch (Exception e) { WorkBoard.Strike(WorkKind.SelfCare, e); }
                }
                return;
            }
            if (!WorkBoard.Active) { return; }
            double now = Timing.TotalTime;
            if (advised.TryGetValue(c, out double last) && now - last < 1.0) { return; }
            if (advised.Count > 64) { advised.Clear(); }
            advised[c] = now;
            string first = why == "suit" ? "穿潛水衣" : why == "fire" ? "滅火" : "損管工作";
            var offer = new WorkOffer(new WorkKey(WorkKind.SelfCare, c.ID), $"自己治療 {c.Name}（先{first}）", "傷勢讓路", 40f,
                siteHull: c.CurrentHull?.ID ?? 0, cls: WorkClass.Support, pinnedTo: c.ID, ttl: 3f);
            try { WorkFeed.Publish(offer); }
            catch (Exception e) { WorkBoard.Strike(WorkKind.SelfCare, e); }
        }
    }
}
