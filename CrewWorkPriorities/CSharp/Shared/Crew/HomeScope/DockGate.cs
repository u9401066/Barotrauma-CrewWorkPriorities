// 2.27.0 (docs/design/2.23-STATION.md §7): one gate for whatever crosses the dock between the sub and our own station. Until then nine
// takers each had a rule of their own for what may go and what a side keeps, and one counted what another then refused.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 過橋 (2.27.0): whether a thing may go to the other side of the dock for a need, and why not. In this order: the players-first gate
    /// (<see cref="TakeGate"/>), what never crosses, then, but for a thing on its way back to its own side and a tank lent to the
    /// other's shelf, what crossed already this stay and how many its side keeps: a rescue takes the last one, an empty machine
    /// people live by leaves the reserve (&lt;Home reserveoxygen reservefuel&gt;), but never more than stock would, stock leaves <see cref="FloorOf"/>, the one table
    /// of what a side keeps. Within one side nobody asks here.
    /// </summary>
    internal static class DockGate
    {
        /// <summary>How many of the thing's kind a side keeps before the other gets any as stock (wired: Harbor.FloorOf).</summary>
        public static Func<Item, HomePlace, int> FloorOf = (item, side) => 0;
        /// <summary>Why the thing never crosses for this need, in words (null: it may; wired: Harbor.StaysPut).</summary>
        public static Func<Item, DrawNeed, string> StaysPut = (item, need) => null;
        /// <summary>It crossed the dock this stay and stays where it went (wired: Harbor.Crossed).</summary>
        public static Func<Item, bool> Crossed = item => false;

        /// <summary>
        /// The thing may go to <paramref name="to"/>. <paramref name="left"/>: how many its side has that would do (not given: more than
        /// it keeps, the caller has counted); <paramref name="has"/>: the side that needs it has one of its own to use.
        /// </summary>
        public static bool May(Item item, HomePlace to, DrawNeed need, out string why, int left = int.MaxValue, bool has = false) =>
            (why = WhyNot(item, to, need, left, has)) == null;

        private static string WhyNot(Item item, HomePlace to, DrawNeed need, int left, bool has)
        {
            if (item == null || item.Removed) { return "不見了"; }
            bool urgent = need is DrawNeed.Rescue or DrawNeed.Critical;
            var verdict = TakeGate.Judge(item);
            // What a player just put down may save a life.
            if (verdict != PlayerFirstVerdict.Free && !(urgent && verdict is PlayerFirstVerdict.Recent or PlayerFirstVerdict.PlayerMade)) { return PlayerFirstRule.Words(verdict); }
            // What a player moves belongs where he puts it (its record goes): one that has to go back was carried off by a bot since.
            if (!urgent && need != DrawNeed.Return && TakeGate.MarkOf(item) == PlayerMark.JustPut) { return "玩家這次停靠放的"; }
            if (StaysPut(item, need) is string stays) { return stays; }
            // Before the next question: a tank sent over full comes back empty for the shelf when the station has none of its own.
            if (need is DrawNeed.Return or DrawNeed.Loan) { return null; }
            if (need != DrawNeed.Rescue && Crossed(item)) { return "這次停靠才搬過來的"; }
            var from = to == HomePlace.Station ? HomePlace.Sub : HomePlace.Station;
            int floor = need == DrawNeed.Rescue || left == int.MaxValue ? 0
                : need != DrawNeed.Critical ? FloorOf(item, from)
                // Never more than the balance would leave: a dark reactor was refused the station's last two rods, which nothing there burns,
                // while the chore that would have brought them waited for the crisis to end.
                : Math.Min(FloorOf(item, from), item.HasTag(Tags.OxygenSource) ? HomeScope.Settings.ReserveOxygen : HomeScope.Settings.ReserveFuel);
            return HomeScope.MayDraw(from, to, need, left, floor, has) ? null : has ? "那邊自己有能用的" : from == HomePlace.Sub ? $"船上要留 {floor} 個" : $"哨站要留 {floor} 個";
        }
    }
}
