// 2.26.2: what the player sees of the residents' work: the household list's row, one line a stay, cwp_status, the round line.
using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.26.2: who of the residents does what, and how many could still help.</summary>
    internal static partial class StationHands
    {
        /// <summary>The station's people now: how many, on a job, to spare, at a counter or desk, busy with their own.</summary>
        private static (int All, int OnJob, int Spare, int Counter, int Own) Count(double now)
        {
            int all = 0, free = 0, counter = 0, own = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!HomeScope.IsDweller(c)) { continue; }
                all++;
                if (HolderOf(c) != null) { continue; }
                string why = WhyBusy(c, now);
                if (why == null || why == RestWords) { free++; }
                else if (why == CounterWords) { counter++; }
                else { own++; }
            }
            return (all, hands.Count, free, counter, own);
        }

        /// <summary>Once a stay, when it has settled: how many of the residents can help, so a zero is never unseen again.</summary>
        private static void NoteStay(double now)
        {
            if (HomeLoop.Stay != HomeMode.Docked || saidStay == HomeLoop.StayNumber || !Fixes.StationHands.On) { return; }
            saidStay = HomeLoop.StayNumber;
            var n = Count(now);
            if (n.All > 0) { Journal.Note("哨站", $"居民 {n.All} 人：能幫忙 {n.OnJob + n.Spare}、顧櫃台或辦公桌 {n.Counter}、在忙自己的 {n.Own}", always: true); }
        }

        /// <summary>The household list's row: who of the residents does what, and how many could still help.</summary>
        private static HouseRow? Row()
        {
            if (!Fixes.StationHands.On || hands.Count == 0) { return null; }
            var n = Count(GameClock.Now);
            var who = Worded.Join("、", ", ", hands.Take(5).Select(h => Worded.Line("house.hand.who", "[name] [work]", ("name", h.Who.Name), ("work", WordOf(h.Offer.Key)))));
            var words = Worded.Line("house.row.hands", "居民 [n] 人在做事：[who]（還有 [free] 人有空）", ("n", $"{hands.Count}"), ("who", who), ("free", $"{n.Spare}"));
            return new HouseRow(words.Zh, HouseBy.Residents, HouseWeight.Hands, words.Said);
        }

        /// <summary>What a resident's job is, in a word.</summary>
        private static Worded WordOf(WorkKey key)
        {
            if (key.Kind == WorkKind.Job)
            {
                return key.Sub == (int)ErrandSource.Refuel ? Worded.Line("house.hand.refuel", "換燃料或氧氣") : Worded.Line("house.hand.haul", "整箱搬空罐");
            }
            return HomeTasks.Of(key) == HomeTask.Clean ? Worded.Line("house.hand.clean", "打掃") : Worded.Line("house.hand.tidy", "收東西");
        }

        /// <summary>cwp_status.</summary>
        internal static string Summary()
        {
            if (!Fixes.StationHands.On) { return "哨站幫手：關閉"; }
            var n = Count(GameClock.Now);
            return $"哨站幫手：這回合接過 {taken} 件、做完 {finished}｜居民 {n.All}：在做 {n.OnJob}、有空 {n.Spare}、櫃台 {n.Counter}、忙自己的 {n.Own}" +
                $"{(hands.Count > 0 ? $"｜{string.Join("、", hands.Select(h => $"{h.Who.Name}（{h.Offer.Label}）"))}" : "")}";
        }

        /// <summary>The round line ("" without a resident's job).</summary>
        internal static string RoundLine() => taken == 0 ? "" : $"哨站居民：接過 {taken} 件、做完 {finished}";
    }
}
