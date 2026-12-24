// 2.22.10.2 K1 (SPEC-2.22.10.2 §1.1, §1.2, K1; the scope proposal's WP-A, §5.2 of the assistant audit): the facts of one copy
// for one ask, gathered here and nowhere else (lint R40: outside Logistics/Supply a scan of the item list that decides locks or
// ownership itself may only become rarer). The union of 2.22.10.1's sets: RescueGate.MayTake/Loose/ItemGate (lock, armory, ban,
// hands, machine output, harm, the dock side and the ownership boundary for a rescue), Teamwork.NearestSpare/StationSpare (our
// own sub's, the station's only for a flagged need, its reserve, stored or loose), BuddyAid.Fetchable, HealthScanner.Free/IsSpare.
// Vanilla's own gates for a search (Ref R158): AIObjectiveGetItem.CheckItem asks Item.HasAccess (official v1.15.40.0
// AIObjectiveGetItem.cs :765-776; decompiled Item.HasAccess, ds_all.cs :44983, idea only) and FindTargetItem skips a container
// tagged dontTakeItems and one whose required items the bot lacks (:503-518); a contained item has its container's hull
// (decompiled ItemContainer.SetContainedItemPositions, ds_all.cs :245539).
using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>2.22.10.2 K1: an ask resolved once, and the facts of one copy under it (the only place they are gathered).</summary>
    internal static partial class SupplySource
    {
        /// <summary>An ask resolved against the game once per question: where, whose, whether it may cross, whether harm is a last resort.</summary>
        private readonly struct Frame
        {
            /// <summary>Whose access counts (the taker, else the user; null: none asked).</summary>
            public readonly Character Who;
            /// <summary>Who walks (null: a delivery).</summary>
            public readonly Character Taker;
            /// <summary>Who uses it (its pocket counts as carried).</summary>
            public readonly Character User;
            /// <summary>The place where it is used, as it is (away possible).</summary>
            public readonly HomePlace Place;
            /// <summary>The side of the dock that counts: <see cref="Place"/>, away counted as the sub (as 2.20.6 always did).</summary>
            public readonly HomePlace Side;
            /// <summary>Whose it should be: the station's for a dweller, the crew's for everyone else (or the ask's For).</summary>
            public readonly HomePlace Consumer;
            /// <summary>Judged on a side of the dock (an ask with a taker); false: a delivery, judged by the ownership boundary only.</summary>
            public readonly bool Sided;
            /// <summary>Pick may bring one over the dock: a life at stake, &lt;CareFixes bringacross&gt; on, our station joined, used at home.</summary>
            public readonly bool Cross;
            /// <summary>Has, Count, Explain and Judge count one over the dock (<see cref="Cross"/> and fetched by name).</summary>
            public readonly bool CountCross;
            /// <summary>2.23.1: a rescue's item fetched as that very item may come out of a machine's output (12-22: the implants lay finished in the fabricator, "成品槽", and no surgeon could be given them).</summary>
            public readonly bool FromOutput;
            /// <summary>A life-critical patient: next to a source of harm is a last resort (2.22.10.1's RescueGate.LastResort).</summary>
            public readonly bool LastResort;
            /// <summary>The ownership boundary's need.</summary>
            public readonly DrawNeed Need;
            /// <summary>What a source keeps on an ordinary draw.</summary>
            public readonly int Reserve;
            /// <summary>The asking errand (its claims are its own).</summary>
            public readonly WorkKey Key;
            /// <summary>Distances are measured from here (the patient, the site, the user).</summary>
            public readonly Vector2 Anchor;

            /// <summary>Builds the frame (only <see cref="Resolve"/>).</summary>
            public Frame(Character who, Character taker, Character user, HomePlace place, HomePlace consumer, bool sided, bool cross, bool byName, bool lastResort,
                DrawNeed need, int reserve, WorkKey key, Vector2 anchor)
            {
                Who = who;
                Taker = taker;
                User = user;
                Place = place;
                Side = place == HomePlace.Away ? HomePlace.Sub : place;
                Consumer = consumer;
                Sided = sided;
                Cross = cross;
                CountCross = cross && byName;
                FromOutput = byName && need == DrawNeed.Rescue;
                LastResort = lastResort;
                Need = need;
                Reserve = reserve;
                Key = key;
                Anchor = anchor;
            }
        }

        /// <summary>
        /// The ask against the game: the place is the site's, else (vanilla's search where the taker stands) the taker's, else the
        /// patient's room's, else the user's (2.22.10.1's RescueGate.Where); crossing as <see cref="Frame.Cross"/>; review round 8
        /// (correct-r8-4): nothing is brought over the dock for a treatment away.
        /// </summary>
        private static Frame Resolve(in SupplyAsk ask)
        {
            var user = ask.User ?? ask.Taker;
            var who = ask.Taker ?? ask.User;
            Submarine sub = ask.Site?.Submarine;
            if (sub == null && ask.FromTaker) { sub = ask.Taker?.Submarine; }
            if (sub == null) { sub = (ask.Patient?.CurrentHull ?? user?.CurrentHull)?.Submarine ?? user?.Submarine; }
            var place = HomeScope.PlaceOf(sub);
            var consumer = ask.For ?? (ask.Patient != null && HomeScope.IsDweller(ask.Patient) ? HomePlace.Station : HomePlace.Sub);
            bool sided = ask.Taker != null;
            bool cross = sided && ask.Life && Fixes.CareBringAcross.On && HomeScope.Station != null && HomeScope.Joined && place != HomePlace.Away;
            bool last = ask.Life && ask.Patient != null && !ask.Patient.Removed && !ask.Patient.IsDead && FirstAidRules.LifeCritical(ask.Patient);
            var anchor = ask.Patient?.WorldPosition ?? ask.Site?.WorldPosition ?? user?.WorldPosition ?? Vector2.Zero;
            return new Frame(who, ask.Taker, user, place, consumer, sided, cross, ask.ByName, last, ask.Need, ask.Reserve, ask.Key, anchor);
        }

        /// <summary>
        /// The facts of one copy (R11: a rescue's ownership is <see cref="HomeScope.RescueSource"/> on the side and
        /// <see cref="HomeScope.RescueAcross"/> over the dock). <paramref name="cross"/>: one over the dock may be brought;
        /// <paramref name="ownSide"/>/<paramref name="ownHome"/>: the consumer has a usable one of its own on that side / at home (then
        /// the other place's is not ours to take); <paramref name="hazardOk"/>: harm is no gate; <paramref name="claims"/>: another
        /// errand's claim is a gate; <paramref name="belowReserve"/>: the source place is at its reserve. <paramref name="across"/>:
        /// the copy lies at home on the other side; <paramref name="own"/>: it is the consumer's.
        /// </summary>
        private static SupplyFacts Facts(Item item, in Frame f, bool cross, bool ownSide, bool ownHome, bool hazardOk, bool claims, bool belowReserve,
            out bool across, out bool own)
        {
            var root = item.GetRootInventoryOwner();
            bool carried = root != null && f.Taker != null && root == f.Taker;
            bool held = root is Character && !carried;
            bool locked = item.ParentInventory?.Locked == true || TakeGate.IsKept(item);
            bool noAccess = !locked && f.Who != null && Armory.IsLocked(item, f.Who);
            bool free = !carried && !held;
            var lying = HomeScope.PlaceOf(item.Submarine ?? root?.Submarine);
            var origin = HomeScope.Origin(item, quiet: true);
            var owner = origin != HomePlace.Away ? origin : lying;
            own = owner == f.Consumer;
            bool onSide;
            bool ownership;
            if (f.Sided)
            {
                onSide = lying != HomePlace.Away && lying == f.Side;
                across = lying != HomePlace.Away && !onSide && f.Place != HomePlace.Away;
                ownership = f.Need != DrawNeed.Rescue || (onSide ? HomeScope.RescueSource(lying, f.Side, origin, f.Consumer, ownSide) : HomeScope.RescueAcross(lying, f.Place, origin, f.Consumer, ownHome));
            }
            else
            {
                // A delivery: our own sub's anywhere; the station's (joined) only for a flagged need (2.22.10.1's StationSpare).
                onSide = lying == HomePlace.Sub || (lying == HomePlace.Station && f.Need != DrawNeed.Normal && HomeScope.IsHome(item.Submarine ?? root?.Submarine));
                across = false;
                ownership = true;
            }
            // The other side's: what the dock's gate says of it.
            if (!own && ownership) { ownership = DockGate.May(item, f.Consumer, f.Need, out _, has: !f.Sided || onSide ? ownSide : ownHome); }
            return new SupplyFacts(
                broken: item.Removed || item.Condition <= 0f,
                illegitimate: HomeScope.Foreign(item),
                locked: locked,
                noAccess: noAccess,
                banned: ItemBans.Banned(item.Prefab),
                heldByOther: held,
                carried: carried,
                machineOutput: free && Fabrication.NotForTaking(item) && !(f.FromOutput && Fabrication.InOutput(item)),
                nearHazard: free && Hazards.Unsafe(item),
                hazardAllowed: hazardOk,
                claimedByOther: free && claims && ClaimedByOther(item, f.Key),
                onTreatSide: onSide || carried,
                mayCross: cross && across,
                ownershipOk: ownership || carried,
                belowReserve: free && belowReserve && !own,
                unreachable: free && item.CurrentHull == null);
        }

        /// <summary>The first hard gate of the item for <paramref name="runner"/> (gone, stolen, locked, no access, banned); null: none.</summary>
        private static SupplyMiss? HardGate(Item item, Character runner)
        {
            if (item.Removed || item.Condition <= 0f) { return SupplyMiss.Broken; }
            if (HomeScope.Foreign(item)) { return SupplyMiss.Stolen; }
            if (item.ParentInventory?.Locked == true || TakeGate.IsKept(item)) { return SupplyMiss.Locked; }
            if (runner != null && Armory.IsLocked(item, runner)) { return SupplyMiss.NoAccess; }
            return ItemBans.Banned(item.Prefab) ? SupplyMiss.Banned : (SupplyMiss?)null;
        }

        /// <summary>The side of the dock where the ask is used (the treatment's side; away counts as the sub), for the words of a caller.</summary>
        internal static HomePlace SideOf(in SupplyAsk ask) => Resolve(ask).Side;

        /// <summary>The item's name and id, as every supply line names it ("Needle #1234"), so a judgement and its fetch can be matched in F3.</summary>
        internal static string Name(Item item) => item == null ? "?" : $"{item.Name} #{item.ID}";
    }
}
