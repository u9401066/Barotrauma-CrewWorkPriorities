using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// How long the fuel lasts: what's in the reactors plus the usable spares, at the rate the rods are burning now
    /// (measured in play, not worked out from the game's formula, so a change to it doesn't break this; in port, the
    /// last voyage's rate). Spent rods only take up room (2.20.7: what no reactor here burns any more; the empties recycle
    /// it), leftovers are fuel and counted apart ("n 根剩的待用完"). Said at every port and at
    /// departure (<see cref="Readiness"/>), and on the radio when it gets low at sea (<see cref="Settings.Reserve"/>).
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>A rod at or below this counts as spent when its own prefab has no recycle recipe to say (vanilla's says 10 %).</summary>
        private const float SpentDefault = 10f;
        private const double WarnCheck = 30.0;
        /// <summary>Said again while still low at most this often (sooner when it halves).</summary>
        private const double WarnAgain = 600.0;

        /// <summary>Per live rod in a reactor, %/s: kept across rounds so the port checklist knows the last voyage's burn.</summary>
        private static ref float voyageRate => ref Lasting.voyageRate;
        private static ref double nextWarnCheck => ref Mine.nextWarnCheck;
        private static ref double warnedAt => ref Mine.warnedAt;
        private static ref float warnedLeft => ref Mine.warnedLeft;

        internal sealed class Outlook
        {
            public int InReactor;
            public float InReactorPercent;
            public int Usable;
            public float SparePercent;
            public int Spent;
            /// <summary>Of the usable ones, the leftovers (2.20.7: below "fresh", used first and burnt up).</summary>
            public int Leftover;
            /// <summary>Minutes everything lasts (infinite when no rate is known).</summary>
            public float Minutes = float.PositiveInfinity;
            /// <summary>The rate is from the last voyage (in port), not measured now.</summary>
            public bool FromLastVoyage;
            public float Total => InReactorPercent + SparePercent;
        }

        internal static Outlook FuelOutlook()
        {
            var o = new Outlook();
            int live = 0;
            // 2.22.2 review (runtime-7, SPEC §3.3): the snapshot's fuel rods (ItemScan, the one walk), not the whole level's
            // items; the switch off walks them as before.
            IEnumerable<Item> items = ItemScan.Snapshot ? ItemScan.Tagged(FuelTag) : ItemScan.World;
            foreach (var item in items)
            {
                if (item.Removed || !item.HasTag(FuelTag)) { continue; }
                if (item.Container?.GetComponent<Reactor>() is Reactor reactor)
                {
                    if (!WorldState.IsCrewSub(item.Submarine) || WorldState.IsDecor(reactor.Item)) { continue; }
                    o.InReactor++;
                    o.InReactorPercent += item.ConditionPercentage;
                    if (item.Condition > 0f) { live++; }
                    continue;
                }
                if (!WorldState.IsCrewSub(item.Submarine) && !(item.GetRootInventoryOwner() is Character owner && owner.OnOurTeam())) { continue; }
                // 2.27.0: nobody feeds a mission's rods to a reactor, nor those in a cabinet the players keep: they last nobody any longer.
                if (HomeScope.NotOurs(item)) { continue; }
                // 2.20.7: spent is what no reactor here burns any more (the empties recycle it); the rest is fuel, leftovers first.
                bool burns = Settings.Leftovers ? WantsToBurn(item) : item.ConditionPercentage > SpentAt(item.Prefab);
                if (!burns) { o.Spent++; }
                else
                {
                    o.Usable++;
                    o.SparePercent += item.ConditionPercentage;
                    if (Settings.Leftovers && item.ConditionPercentage < Settings.Fresh) { o.Leftover++; }
                }
            }
            // Every live rod in a reactor burns at about the measured rate: that much of a rod per second in all.
            float burn = watches.Values.Where(w => w.Rate > 0f && w.Container?.Inventory != null)
                .Sum(w => w.Rate * w.Container.Inventory.AllItems.Count(r => r.HasTag(FuelTag) && r.Condition > 0f));
            bool atPort = Level.IsLoadedFriendlyOutpost;
            if (burn > 0f && live > 0 && !atPort) { voyageRate = burn / live; }
            if ((burn <= 0f || atPort) && voyageRate > 0f && live > 0)
            {
                burn = voyageRate * live;
                o.FromLastVoyage = true;
            }
            if (burn > 0f) { o.Minutes = o.Total / burn / 60f; }
            return o;
        }

        /// <summary>Too little: under <see cref="Settings.Reserve"/> minutes, or with no rate known, under <see cref="Settings.ReserveRods"/> rods in all.</summary>
        internal static bool IsLow(Outlook o) =>
            !float.IsInfinity(o.Minutes) ? o.Minutes < Settings.Reserve : o.Total < Settings.ReserveRods * 100f;

        /// <summary>"燃料：爐內 2 根剩 33%，備用能用 3 根（240%），以現在的耗用約 95 分鐘；2 根剩的待用完；用完的 12 根待回收".</summary>
        internal static string OutlookText(Outlook o)
        {
            string time = float.IsInfinity(o.Minutes) ? $"，合計約 {o.Total / 100f:0.#} 根" : $"，以{(o.FromLastVoyage ? "上一趟" : "現在")}的耗用約 {o.Minutes:0} 分鐘";
            return $"燃料：爐內 {o.InReactor} 根剩 {o.InReactorPercent:0}%，備用能用 {o.Usable} 根（{o.SparePercent:0}%）{time}" +
                $"{(o.Leftover > 0 ? $"；{o.Leftover} 根剩的待用完" : "")}{(o.Spent > 0 ? $"；用完的 {o.Spent} 根{(Settings.Leftovers ? "待回收" : "佔空間，可以拆解回收")}" : "")}";
        }

        /// <summary>At sea, every <see cref="WarnCheck"/> seconds: low fuel is said on the radio, again when it halves or after a while.</summary>
        private static void WarnIfLow(double now)
        {
            if (!Settings.Warn || now < nextWarnCheck) { return; }
            nextWarnCheck = now + WarnCheck;
            if (Level.IsLoadedFriendlyOutpost || now - WorldState.RoundStart < 60.0) { return; }
            var o = FuelOutlook();
            if (!IsLow(o))
            {
                warnedLeft = float.PositiveInfinity;
                return;
            }
            float left = float.IsInfinity(o.Minutes) ? o.Total : o.Minutes;
            if (now - warnedAt < WarnAgain && left > warnedLeft / 2f) { return; }
            warnedAt = now;
            warnedLeft = left;
            string text = $"燃料不多了！{OutlookText(o)}。";
            Log($"[CWP 燃料] {text}", Color.Orange);
            Speech.Say(Speech.Anyone(c => Speech.IsJob(c, "engineer")), Talk.Report, Topic.Readiness, text, "cwpfuellow", 120f, crew: true);
        }
    }
}
