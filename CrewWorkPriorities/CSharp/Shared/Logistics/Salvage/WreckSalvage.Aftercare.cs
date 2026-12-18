// 2.22.7 review (salvage-7): a site run that ends with items still on the carrier (a hostile seen, our sub moving, the lease
// taken back) leaves no executor to bring them in: the bot comes home through vanilla's find safety. What it holds is then
// counted when it is aboard (帶回 and the ledger's 補回), and a big item held in both hands (a heavy suit) is put down in the
// dry room the bot stands in, where the floor sweep shelves it; small items in pockets are the tidy pass's (Storage.Tidy).
// The smallest part of the spec's "carriers come home"; 2.22.8 adds the return-only haul for a hostile (WreckSalvage.Return.cs).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 review (salvage-7): what an ended site run still had on its carrier.</summary>
    internal static partial class WreckSalvage
    {
        /// <summary>One item still on a carrier after its run ended.</summary>
        private sealed class After
        {
            /// <summary>The item.</summary>
            public Item Item;
            /// <summary>The carrier.</summary>
            public Character Bot;
            /// <summary>The site it came from (its record; null: forgotten).</summary>
            public SalvageSites.Site Site;
            /// <summary>When the run ended.</summary>
            public double Since;
        }

        /// <summary>The items still on carriers (at most <see cref="AfterMax"/>).</summary>
        private static readonly List<After> afters = new List<After>();
        /// <summary>An item not brought in this long after its run ended is no longer followed (s).</summary>
        private const double AfterKeep = 900.0;
        /// <summary>The most items followed at once.</summary>
        private const int AfterMax = 64;

        /// <summary>
        /// A site run ended: its items brought now are counted; the ones still on <paramref name="bot"/> are followed until they
        /// are aboard. The number counted now.
        /// </summary>
        private static int CountRun(List<Item> items, Character bot, SalvageSites.Site site, double now)
        {
            int n = 0;
            foreach (var item in items)
            {
                if (item == null || item.Removed) { continue; }
                if (Brought(item, bot))
                {
                    Count(item, site);
                    n++;
                }
                else if (item.IsOwnedBy(bot) && afters.Count < AfterMax) { afters.Add(new After { Item = item, Bot = bot, Site = site, Since = now }); }
            }
            return n;
        }

        /// <summary>One item brought home: the round's and the site's tally and the ledger's 補回 (D8's trip line).</summary>
        private static void Count(Item item, SalvageSites.Site site)
        {
            SiteBrought++;
            // 2.22.7 recheck 2 (r2a-7): an item without a role (a ledger gap's) is tallied in the last slot, "other".
            int i = SlotOf(item);
            if (site != null) { site.Brought[i]++; }
            StockLedger.Salvaged(RoleWord(i), 1); // 2.22.7 K3 merge (NOTES-K1 §5)
        }

        /// <summary>
        /// Once a second (from Publish): each followed item aboard is counted; a big one still in the carrier's hands aboard, in
        /// a dry room of ours with no live run, is put down there for the floor sweep. Gone, dead carrier or too old: forgotten.
        /// </summary>
        private static void StepAfter(double now)
        {
            for (int i = afters.Count - 1; i >= 0; i--)
            {
                var a = afters[i];
                if (a.Item.Removed || a.Bot == null || a.Bot.Removed || a.Bot.IsDead || now - a.Since > AfterKeep)
                {
                    afters.RemoveAt(i);
                    continue;
                }
                if (Brought(a.Item, a.Bot))
                {
                    Count(a.Item, a.Site);
                    afters.RemoveAt(i);
                    continue;
                }
                if (!a.Item.IsOwnedBy(a.Bot))
                {
                    afters.RemoveAt(i);
                    continue;
                }
                if (Haul.HandsOnly(a.Item) && a.Bot.CurrentHull is Hull room && WorldState.IsCrewSub(a.Bot.Submarine) && !OnAnyRun(a.Bot) &&
                    a.Bot.AIController is HumanAIController ai && !ai.NeedsDivingGear(room, out _))
                {
                    a.Item.Drop(a.Bot);
                    Log.Detail(LogArea.Logistics, $"[CWP 拾回] {a.Bot.Name} 把帶回的 {a.Item.Name} 放在 {room.DisplayName}（收納會掃去放好）");
                }
            }
        }

        /// <summary>The bot holds a live site run now.</summary>
        private static bool OnAnyRun(Character bot)
        {
            foreach (var pair in siteRuns)
            {
                if (pair.Key.Live && pair.Key.Bot == bot) { return true; }
            }
            return false;
        }
    }
}
