using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The home scope's pure rules, on plain values so cwp:selftest checks them without a round or the DLC: when the station
    /// counts (each tier), which place a sub is, the order between places, who may go to the station, and what may raise
    /// a crisis where.
    /// </summary>
    internal static partial class HomeScope
    {
        /// <summary>
        /// The station counts: our team, an outpost, and connected to the main sub (the general tier, <paramref name="life"/>
        /// false: a dock state, it doesn't flicker); the life tier also while crew are inside or left less than
        /// <paramref name="linger"/> s ago. Keyed on the team and the outpost flag only, never on the level's "friendly
        /// outpost" flag (false on Home &amp; Harbor's connection levels, where only the entrance loads; a lint keeps it so).
        /// </summary>
        internal static bool Counts(bool life, bool ownTeam, bool isOutpost, bool connected, bool crewInside, double secondsSinceCrewLeft, double linger) =>
            ownTeam && isOutpost && (connected || (life && (crewInside || secondsSinceCrewLeft < linger)));

        /// <summary>The general tier on plain values: a crew sub, or the station while joined and the &lt;Home&gt; switch is on.</summary>
        internal static bool Home(bool crewSub, bool enabled, bool isStation, bool joined) => crewSub || (enabled && isStation && joined);

        /// <summary>The life tier on plain values: a crew sub, or the station while it counts for life support (no switch).</summary>
        internal static bool LifeHome(bool crewSub, bool isStation, bool stationLife) => crewSub || (isStation && stationLife);

        /// <summary>Which place: a crew sub is the sub (never an outpost, so both can't hold), our own outpost the station, the rest away.</summary>
        internal static HomePlace Place(bool crewSub, bool ownOutpost) =>
            crewSub ? HomePlace.Sub : ownOutpost ? HomePlace.Station : HomePlace.Away;

        /// <summary>
        /// The order between places, every home dispatcher's sort key and tie-break (not a priority factor: 60 × 0.6 still
        /// beats 30): life-critical work first wherever it is, then the sub's ordinary work, then the station's.
        /// </summary>
        internal static int Rank(bool lifeCritical, HomePlace place) => lifeCritical ? 0 : place == HomePlace.Sub ? 1 : 2;

        /// <summary>
        /// The sub first for ordinary work that goes one by one (the ward round's next visit, where the medic stands by;
        /// checked by cwp:selftest): the candidates not in our station when there are any, else all of them.
        /// </summary>
        internal static List<T> SubFirst<T>(IEnumerable<T> candidates, System.Func<T, HomePlace> place)
        {
            var all = candidates.ToList();
            var first = all.Where(c => place(c) != HomePlace.Station).ToList();
            return first.Count > 0 ? first : all;
        }

        /// <summary>How many may work in the station at once: &lt;Home stationhands&gt; while the sub has open ordinary work, anyone when it has none.</summary>
        internal static int StationCap(bool subHasOrdinaryWork, int stationHands) => subHasOrdinaryWork ? stationHands : int.MaxValue;

        /// <summary>
        /// 2.22.1 (&lt;HomeFixes watch&gt;): how many bots the gate keeps aboard for the sub: none more while a watch holds the
        /// Keep lease aboard (<paramref name="watchHeld"/>: it is the one who stays), else &lt;Home subwatch&gt; as in 2.22.0.
        /// </summary>
        internal static int SubWatchFor(bool watchHeld, int subWatch) => watchHeld ? 0 : subWatch;

        /// <summary>
        /// A bot may take a station job: life-critical ones unless a recall is on and the bot isn't in the station already;
        /// ordinary ones only while the sub doesn't need hands, no recall is on, fewer than <paramref name="cap"/> work there
        /// (CWP's jobs and vanilla's revealed targets), and at least <paramref name="subWatch"/> available managed bots stay
        /// aboard (<paramref name="aboardCount"/> counts them). The watch is only asked of a bot leaving the sub: one already
        /// in the station, or already on a station job (<paramref name="incumbent"/>), takes nobody off the sub, and refusing
        /// it would send nobody back aboard either.
        /// </summary>
        internal static bool MayStaff(bool lifeCritical, int onStationJobs, int cap, int aboardCount, int subWatch, bool subNeedsHands, bool recall, bool botInStation,
            bool incumbent = false)
        {
            if (lifeCritical) { return !recall || botInStation; }
            bool watchKept = botInStation || incumbent || aboardCount - 1 >= subWatch;
            return !subNeedsHands && !recall && watchKept && onStationJobs < cap;
        }

        /// <summary>
        /// The sub needs every hand (<see cref="SubNeedsHands"/>): damage control's crisis (level 2), intruders aboard, a fire
        /// aboard, or a departure recall. Ordinary station jobs are then released.
        /// </summary>
        internal static bool NeedsHands(int damageLevel, bool boarded, int intrudersAboard, bool subFire, bool recall) =>
            damageLevel >= 2 || (boarded && intrudersAboard > 0) || subFire || recall;

        /// <summary>
        /// Whether a room in <paramref name="room"/> feeds the crisis state of <paramref name="crisis"/>: the sub's (damage
        /// control's Active, Level, Flooding) only from sub rooms, occupied or not; the station's life-critical assessment
        /// only from occupied station rooms (an empty station room is ordinary work). A station room never raises the
        /// sub's, and its "suit up" reaches only the people in the station.
        /// </summary>
        internal static bool CountsForCrisis(HomePlace room, bool occupied, HomePlace crisis) =>
            room == crisis && (room == HomePlace.Sub || (room == HomePlace.Station && occupied));

        /// <summary>
        /// The ownership boundary for storing: only sub ↔ station is refused. What came from away (wreck loot, ore,
        /// salvage, things found in the water) may go into either place, and a container away is no business of home.
        /// </summary>
        internal static bool MayStore(HomePlace origin, HomePlace container) =>
            origin == HomePlace.Away || container == HomePlace.Away || origin == container;

        /// <summary>
        /// Taking from one place for use in another: always within one place; across places only for a flagged need
        /// while the consumer has nothing usable of its own. A rescue ignores the source's reserve (a life outranks the next
        /// voyage); a critical need leaves the reserve there. Normal needs (loadout, comfort, upgrades, crafting stock,
        /// the station's reactor fuel) never cross. A restock (2.20.7) is no emergency and a transfer for good: it takes
        /// only what the source holds above its reserve, whatever the consumer still has (it is below its own reserve).
        /// </summary>
        internal static bool MayDraw(HomePlace source, HomePlace consumer, DrawNeed need, int sourceLeft, int sourceReserve, bool consumerHasUsable) =>
            source == consumer || (need == DrawNeed.Restock && sourceLeft > sourceReserve) ||
            (!consumerHasUsable && (need == DrawNeed.Rescue || (need == DrawNeed.Critical && sourceLeft > sourceReserve)));

        /// <summary>
        /// Taking something for a rescue (a mask for the suffocating, medicine for a waiting patient), on plain values
        /// (checked by cwp:selftest): it lies at home on the side of the dock where it is fetched (<paramref name="fetchSide"/>:
        /// vanilla's search by identifier, AIObjectiveGetItem.FindTargetItem through Submarine.GetItems(alsoFromConnectedSubs),
        /// skips a connected sub of another type (IsEntityFoundOnThisSub: an outpost docked to the main sub), so the sub's
        /// stock is out of reach of a search started in the station and the reverse; a fetch of one given item walks across,
        /// see <see cref="RescueAcross"/>), and it is the consumer's own or, as a rescue that ignores the reserve, the other
        /// place's while the consumer has none usable on that side (<paramref name="consumerHasUsable"/>). What came from away
        /// belongs where it lies.
        /// </summary>
        internal static bool RescueSource(HomePlace itemSide, HomePlace fetchSide, HomePlace origin, HomePlace consumer, bool consumerHasUsable) =>
            itemSide != HomePlace.Away && itemSide == fetchSide &&
            MayDraw(origin == HomePlace.Away ? itemSide : origin, consumer, DrawNeed.Rescue, 0, 0, consumerHasUsable);

        /// <summary>
        /// 2.22.10.1 (&lt;CareFixes bringacross&gt;, checked by cwp:selftest): a rescue's item that lies at home on the other side
        /// of the dock from the treatment (<paramref name="treatSide"/>) may be brought over by an errand that fetches that
        /// very item (vanilla's AIObjectiveGetItem for one item walks to it across the docking hatch): the consumer's own
        /// always (it is only carried to the other side, its record stays), the other place's only while the consumer has
        /// nothing usable at home on either side (<paramref name="consumerHasUsableAtHome"/>). What came from away belongs where it lies.
        /// </summary>
        internal static bool RescueAcross(HomePlace itemSide, HomePlace treatSide, HomePlace origin, HomePlace consumer, bool consumerHasUsableAtHome) =>
            itemSide != HomePlace.Away && treatSide != HomePlace.Away && itemSide != treatSide &&
            MayDraw(origin == HomePlace.Away ? itemSide : origin, consumer, DrawNeed.Rescue, 0, 0, consumerHasUsableAtHome);

        /// <summary>
        /// The consumer's own item counts as "has usable" only when it fits, is worth using (a 10 % tank isn't), isn't
        /// locked away and can be reached: one spent tank must not block a draw.
        /// </summary>
        internal static bool Usable(bool fits, bool worth, bool locked, bool reachable) => fits && worth && !locked && reachable;

        /// <summary>
        /// A bot may put on (or use up) a piece of gear of this origin where it stands (checked by cwp:selftest): the crew's
        /// own (the sub's) and what came from away anywhere at home; the station's only by a bot that is in the station
        /// (a suit for a flood or a trip out from there). A worn station suit stays the station's and goes back there.
        /// </summary>
        internal static bool MayWear(HomePlace origin, HomePlace standing) => origin != HomePlace.Station || standing == HomePlace.Station;

        /// <summary>
        /// The one exception to the storing boundary (2.20.7, on plain values): a tank or cell may be put on a refill shelf
        /// or charging dock of home, the other place's too while its own place has none that works
        /// (<paramref name="ownSideRefills"/> false: the station's shelf with no oxygen generator linked). Its origin stays,
        /// and it goes back once full. What came from away may use either place's, like storing.
        /// </summary>
        internal static bool MayRefillAt(HomePlace origin, HomePlace shelf, bool ownSideRefills) =>
            shelf != HomePlace.Away && (origin == shelf || origin == HomePlace.Away || !ownSideRefills);

        /// <summary>
        /// <see cref="MayRefillAt(HomePlace, HomePlace, bool)"/> for this item and shelf (by the item's origin and where the
        /// shelf is); whether the item's own place has a working refiller is the caller's to say (storage knows). Without an
        /// own station, any shelf.
        /// </summary>
        internal static bool MayRefillAt(Barotrauma.Item item, Barotrauma.Item shelf, bool ownSideRefills) =>
            item != null && shelf != null && (Station == null || MayRefillAt(Origin(item, quiet: true), PlaceOf(shelf.Submarine), ownSideRefills));

        /// <summary>Deconstructing or salvaging: never the station's property (what came from away or the sub's own may go).</summary>
        internal static bool MaySalvage(HomePlace origin) => origin != HomePlace.Station;

        /// <summary>
        /// A thing of one home place lies in the other (2.21.0 g5: it gets its saved origin tag at the undock, and the
        /// departure says so); what came from away, or lies away, is nobody's to bring back.
        /// </summary>
        internal static bool Lent(HomePlace record, HomePlace lying) => record != HomePlace.Away && lying != HomePlace.Away && record != lying;

        /// <summary>
        /// The record an item keeps when someone takes it (null: none). Its own record sticks; else the record of what it
        /// sits in (a tank out of a station mask); a move within the taker's own inventory, or a thing that was only
        /// just made, gets none; from a crew member's hands (<paramref name="fromCarrier"/>) it is the sub's (they carried
        /// it with no record); else it belongs where it lay (a dweller's things where the dweller is).
        /// </summary>
        internal static HomePlace? TakenRecord(HomePlace? own, HomePlace? outer, bool sameOwner, bool fromCarrier, bool fresh, HomePlace lying) =>
            own ?? outer ?? (sameOwner || fresh ? (HomePlace?)null : fromCarrier ? HomePlace.Sub : lying);

        /// <summary>
        /// The ownership guard on vanilla's container search: a bot of the crew (not a player) never puts a thing of one home
        /// place into the other's containers. It doesn't ask zoned storage at all: off, an unmanaged bot, a bot off the crew
        /// sub or nothing found there all used to hand the choice back to vanilla, which then shelved sub tanks in the
        /// station. The station's dwellers (not of the crew) put away their own things as Home &amp; Harbor has them do.
        /// </summary>
        internal static bool GuardRefuses(bool player, bool crew, HomePlace origin, HomePlace place) => !player && crew && !MayStore(origin, place);

        /// <summary>
        /// The speaker rule for a warning about a place (checked by cwp:selftest): a bot at home (the life tier: the sub, or
        /// the station while it counts) that is in that place or in one joined to it. It is the preference, so a warning is
        /// never dropped for want of such a bot.
        /// </summary>
        internal static bool Speaks(bool speakerLifeHome, bool samePlace, bool connected) => speakerLifeHome && (samePlace || connected);

        /// <summary>
        /// Where to take someone who can't breathe (lower is better, checked by cwp:selftest; the caller keeps to rooms that
        /// can be walked to from the patient's): a room with at least <paramref name="breathe"/> % oxygen that no drag gave up
        /// on, the nearest first, with the patient's own place counting <see cref="SamePlaceBonus"/> closer, so a patient
        /// isn't hauled through the docking hatch when a room with air is next door on this side. Infinity: not a room to go to.
        /// </summary>
        internal static float RankBreathable(float distance, bool samePlace, float oxygen, float breathe, bool blocked) =>
            blocked || oxygen < breathe ? float.PositiveInfinity : distance + (samePlace ? 0f : SamePlaceBonus);

        /// <summary>
        /// Working from one home place on the other's machine with what is fetched where the bot stands (checked by
        /// cwp:selftest): the bot on the sub and the target in our station, or the reverse. Away is never home's business.
        /// </summary>
        internal static bool CrossesHome(HomePlace botSide, HomePlace targetSide) =>
            botSide != HomePlace.Away && targetSide != HomePlace.Away && botSide != targetSide;

        /// <summary>
        /// A crew member hurt or down is a patient the crew can know of here (checked by cwp:selftest): on a crew sub; in our
        /// station while it is home; and down or out of breath there on the life tier too (the station counts for life
        /// support), so a player left in an undocked station who collapses still gets air.
        /// </summary>
        internal static bool PatientHere(bool crewSub, bool station, bool stationHome, bool stationLife, bool lifeCritical) =>
            crewSub || (station && (stationHome || (lifeCritical && stationLife)));

        /// <summary>
        /// A resident machine of the station (Home &amp; Harbor's workstation, pen, planter: every resource generator) by its
        /// component types' names, as declared to <see cref="HomeFacts"/> (2.22.7, H1: the names are the adapter's; none
        /// declared: false).
        /// </summary>
        internal static bool IsHarborMachineType(IReadOnlyList<string> typeNames) => HomeFacts.KindOfChain(typeNames) != 0;
    }
}
