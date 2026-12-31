// 2.22.10.2 K1 (SPEC-2.22.10.2 K1, the scope proposal's WP-A): which copy to fetch. Replaces RescueGate.NearestTakeable,
// NearestAcross and Across, and Teamwork.NearestSpare and StationSpare (each kept its own test; the spare search let a locked
// copy, one next to a source of harm or one in a machine's output through, so the runner fetched a different copy than the
// rescue gate had judged). Kept from 2.22.10.1 and its reviews: the side of the dock where the item is used first, then over the
// dock (bringacross, a life at stake); the best remedy first over the dock (medical-r1-1); next to a source of harm only for a
// life-critical patient and only when no safe copy of any of them is there (correct-r8-2); the consumer's own first (the other
// place's only while it has none: HomeScope.RescueSource/RescueAcross, DockGate); a delivery from the station only stored or loose
// and above a critical need's reserve (StationSpare). Not hot: asked at a decision (about once a second per errand at most).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.10.2 K1: the copy to fetch for an ask (<see cref="Pick(IReadOnlyList{Identifier}, in SupplyAsk, out SupplyMiss)"/> and its kin).</summary>
    internal static partial class SupplySource
    {
        /// <summary>How the identifiers of a pick are weighed.</summary>
        private enum Order
        {
            /// <summary>In the order given (the best remedy first).</summary>
            BestFirst,
            /// <summary>On the side of the dock, the nearest of any (the CPR runner, 2.21.0 g2); over the dock in the order given.</summary>
            Nearest,
            /// <summary>Over the dock only, in the order given (bringacross: nothing on the side helps).</summary>
            AcrossOnly,
            /// <summary>On the side of the dock only, the nearest of any (vanilla's own search reaches no further).</summary>
            SideOnly,
        }

        /// <summary>The best candidates of one identifier (or one match): on the side and over the dock, the consumer's own or not, safe or by harm.</summary>
        private struct Slots
        {
            /// <summary>The nearest safe copy on the side that is the consumer's own.</summary>
            public Item SideOwn;
            /// <summary>The nearest safe copy on the side that is the other place's.</summary>
            public Item SideOther;
            /// <summary>The nearest copy on the side, next to a source of harm too (a last resort).</summary>
            public Item SideRisky;
            /// <summary>The nearest safe copy over the dock that is the consumer's own.</summary>
            public Item FarOwn;
            /// <summary>The nearest safe copy over the dock that is the other place's.</summary>
            public Item FarOther;
            /// <summary>The nearest copy over the dock, next to a source of harm too (a last resort).</summary>
            public Item FarRisky;
            /// <summary>Squared distance of <see cref="SideOwn"/>.</summary>
            public float DSideOwn;
            /// <summary>Squared distance of <see cref="SideOther"/>.</summary>
            public float DSideOther;
            /// <summary>Squared distance of <see cref="SideRisky"/>.</summary>
            public float DSideRisky;
            /// <summary>Squared distance of <see cref="FarOwn"/>.</summary>
            public float DFarOwn;
            /// <summary>Squared distance of <see cref="FarOther"/>.</summary>
            public float DFarOther;
            /// <summary>Squared distance of <see cref="FarRisky"/>.</summary>
            public float DFarRisky;
            /// <summary>Copies that pass and are not the consumer's (the source place's count for a flagged need's reserve).</summary>
            public int OthersLeft;
            /// <summary>The reason of the refused copy nearest to usable (<see cref="SupplyRules.Rank"/>); None: none refused.</summary>
            public SupplyMiss Why;
            /// <summary>Some copy was looked at.</summary>
            public bool Any;
        }

        /// <summary>The per-identifier slots of one pick (reused; picks don't nest).</summary>
        private static ref Slots[] picked => ref Mine.picked;

        /// <summary>
        /// The CPR runner's pick (2.21.0 g2; 2.22.10.1 bringacross): on the patient's side the nearest copy of any of
        /// <paramref name="ids"/>, else one over the dock in their order; <paramref name="across"/>: the copy lies over the dock.
        /// </summary>
        internal static Item PickNearest(IReadOnlyList<Identifier> ids, in SupplyAsk ask, out SupplyMiss why, out bool across, Func<Item, bool> usable = null) => PickIds(ids, ask, Order.Nearest, out why, out across, usable);

        /// <summary>Only over the dock, in the order of <paramref name="ids"/> (bringacross, when nothing on the treatment's side helps).</summary>
        internal static Item PickAcross(IReadOnlyList<Identifier> ids, in SupplyAsk ask, out SupplyMiss why, Func<Item, bool> usable = null) => PickIds(ids, ask, Order.AcrossOnly, out why, out _, usable);

        /// <summary>On the side of the dock where it is used only, the nearest copy of any of <paramref name="ids"/> (2.22.10.1's RescueGate.NearestTakeable).</summary>
        internal static Item PickOnSide(IReadOnlyList<Identifier> ids, in SupplyAsk ask, out SupplyMiss why, Func<Item, bool> usable = null) => PickIds(ids, ask, Order.SideOnly, out why, out _, usable);

        /// <summary>The pick over identifiers (see <see cref="Order"/>).</summary>
        private static Item PickIds(IReadOnlyList<Identifier> ids, in SupplyAsk ask, Order order, out SupplyMiss why, out bool across, Func<Item, bool> usable = null)
        {
            why = SupplyMiss.Unreachable;
            across = false;
            if (ids == null || ids.Count == 0 || (ask.Taker ?? ask.User) == null) { return null; }
            var f = Resolve(ask);
            if (picked.Length < ids.Count) { picked = new Slots[ids.Count * 2]; }
            var best = SupplyMiss.None;
            bool any = false;
            for (int k = 0; k < ids.Count; k++)
            {
                var s = new Slots();
                var copies = Copies(ids[k]);
                for (int i = 0; i < copies.Count; i++)
                {
                    if (usable == null || usable(copies[i])) { Gather(copies[i], f, f.Cross, ref s); }
                }
                picked[k] = s;
                if (s.Any) { any = true; }
                if (s.Why != SupplyMiss.None && (best == SupplyMiss.None || SupplyRules.Rank(s.Why) < SupplyRules.Rank(best))) { best = s.Why; }
            }
            Item item = order == Order.AcrossOnly ? null : order == Order.BestFirst ? FirstSide(ids.Count, f) : NearestSide(ids.Count, f);
            if (item == null && order != Order.SideOnly)
            {
                for (int k = 0; k < ids.Count && item == null; k++) { item = Far(picked[k], f, risky: false); }
                for (int k = 0; k < ids.Count && item == null; k++) { item = Far(picked[k], f, risky: true); }
                across = item != null;
            }
            // 2.22.10.2 review (spec-10): no copy at all is said as such, not as "走不到".
            why = item != null ? SupplyMiss.None : any && best != SupplyMiss.None ? best : any ? SupplyMiss.Unreachable : SupplyMiss.NoneAboard;
            return item;
        }

        /// <summary>On the side, the first identifier with a safe copy; then (a last resort) the first with one by harm.</summary>
        private static Item FirstSide(int n, in Frame f)
        {
            for (int k = 0; k < n; k++) { if (Side(picked[k], f, risky: false, out _) is Item item) { return item; } }
            for (int k = 0; k < n; k++) { if (Side(picked[k], f, risky: true, out _) is Item item) { return item; } }
            return null;
        }

        /// <summary>On the side, the nearest safe copy of any identifier; then (a last resort) the nearest by harm.</summary>
        private static Item NearestSide(int n, in Frame f)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                Item best = null;
                float bestD = float.MaxValue;
                for (int k = 0; k < n; k++)
                {
                    if (Side(picked[k], f, pass == 1, out float d) is Item item && d < bestD) { best = item; bestD = d; }
                }
                if (best != null) { return best; }
            }
            return null;
        }

        /// <summary>
        /// The side's copy of one slot set: the consumer's own while it has one; else the other place's unless a flagged need's
        /// reserve keeps it; <paramref name="risky"/>: by harm too, only as a last resort.
        /// </summary>
        private static Item Side(in Slots s, in Frame f, bool risky, out float d)
        {
            d = float.MaxValue;
            if (risky)
            {
                if (!f.LastResort || s.SideRisky == null) { return null; }
                d = s.DSideRisky;
                return s.SideRisky;
            }
            if (s.SideOwn != null) { d = s.DSideOwn; return s.SideOwn; }
            if (s.SideOther == null || ReserveKeeps(s, f)) { return null; }
            d = s.DSideOther;
            return s.SideOther;
        }

        /// <summary>The copy over the dock of one slot set: the consumer's own first; <paramref name="risky"/>: by harm, only as a last resort.</summary>
        private static Item Far(in Slots s, in Frame f, bool risky)
        {
            if (!f.Cross) { return null; }
            if (risky) { return f.LastResort && s.SideOwn == null ? s.FarRisky : null; }
            return s.FarOwn ?? (s.SideOwn == null ? s.FarOther : null);
        }

        /// <summary>A flagged need's reserve keeps the other place's copies (as DockGate: a critical need or a restock only above it).</summary>
        private static bool ReserveKeeps(in Slots s, in Frame f) =>
            f.Reserve > 0 && (f.Need == DrawNeed.Critical || f.Need == DrawNeed.Restock) && s.OthersLeft <= f.Reserve;

        /// <summary>
        /// The nearest item matching <paramref name="match"/> that passes (the one walk over the item list per pick). 2.22.10.2
        /// recheck 2 (r2a-5): nothing matching is "走不到" (Unreachable), never "船上沒有": the caller's filter may leave out copies
        /// that are aboard (the one given up on, a pocketed one); NoneAboard is the identifier picks' word only.
        /// </summary>
        private static Item PickMatch(Func<Item, bool> match, in SupplyAsk ask, out SupplyMiss why)
        {
            why = SupplyMiss.Unreachable;
            if (match == null || (ask.Taker ?? ask.User) == null) { return null; }
            var f = Resolve(ask);
            var s = new Slots();
            var world = ItemScan.World;
            for (int i = 0; i < world.Count; i++)
            {
                var item = world[i];
                if (item.Removed || !match(item)) { continue; }
                Gather(item, f, f.Cross, ref s);
            }
            var found = Side(s, f, false, out _) ?? Side(s, f, true, out _) ?? Far(s, f, false) ?? Far(s, f, true);
            why = found != null ? SupplyMiss.None : s.SideOther != null && ReserveKeeps(s, f) ? SupplyMiss.Reserve : s.Any && s.Why != SupplyMiss.None ? s.Why :
                SupplyMiss.Unreachable;
            return found;
        }

        /// <summary>
        /// One copy into the slots: a pick is a fetch, so never out of a pocket; a delivery from the station only stored or loose
        /// (Storage.MayTakeFrom: never the tank feeding a dispenser, nor one in someone's mask). 2.22.10.2 recheck 2 (r2a-2): a copy
        /// in the taker's or the user's own pocket is no refusal (it is not "in someone else's hands"; it is aboard).
        /// </summary>
        private static void Gather(Item item, in Frame f, bool cross, ref Slots s)
        {
            s.Any = true;
            if (item.GetRootInventoryOwner() is Character holder)
            {
                if (holder != f.Taker && holder != f.User) { Refused(ref s, SupplyMiss.InHands); }
                return;
            }
            if (!f.Sided && HomeScope.PlaceOf(item.Submarine) == HomePlace.Station && !Storage.MayTakeFrom(item.Container)) { return; }
            var facts = Facts(item, f, cross, false, false, true, true, false, out bool across, out bool own);
            var why = SupplyRules.Judge(facts);
            if (why != SupplyMiss.None)
            {
                Refused(ref s, why);
                return;
            }
            if (!own) { s.OthersLeft++; }
            float d = Vector2.DistanceSquared(item.WorldPosition, f.Anchor);
            if (facts.NearHazard)
            {
                if (!f.LastResort) { Refused(ref s, SupplyMiss.Hazard); }
            }
            else if (across)
            {
                if (own) { Keep(ref s.FarOwn, ref s.DFarOwn, item, d); } else { Keep(ref s.FarOther, ref s.DFarOther, item, d); }
            }
            else if (own) { Keep(ref s.SideOwn, ref s.DSideOwn, item, d); }
            else { Keep(ref s.SideOther, ref s.DSideOther, item, d); }
            if (across) { Keep(ref s.FarRisky, ref s.DFarRisky, item, d); } else { Keep(ref s.SideRisky, ref s.DSideRisky, item, d); }
        }

        /// <summary>The nearer of the kept one and this one.</summary>
        private static void Keep(ref Item kept, ref float keptD, Item item, float d)
        {
            if (kept != null && keptD <= d) { return; }
            kept = item;
            keptD = d;
        }

        /// <summary>Notes a refusal: the reason nearest to usable stays.</summary>
        private static void Refused(ref Slots s, SupplyMiss why)
        {
            if (s.Why == SupplyMiss.None || SupplyRules.Rank(why) < SupplyRules.Rank(s.Why)) { s.Why = why; }
        }
    }
}
