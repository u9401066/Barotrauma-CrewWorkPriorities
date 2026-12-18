// contract 2.22.1 (base commit). Owner after fan-out: P4 station. Its switches and numbers on <HomeFixes> in priorities.xml
// (written by the base with its note; the owner keeps its attributes' lines of the note). cwp_board legacy turns every
// switch off for the round (Fixes.LegacyRound).
namespace CrewWorkPriorities
{
    /// <summary>&lt;HomeFixes&gt; (2.22.1 母港自主, SPEC §9): the station's spares, the surplus, the tidying, the docked summary and the departure. On by default; "false" is 2.22.0.</summary>
    internal static partial class Fixes
    {
        /// <summary>surplus (P4, D6): what the sub holds above its targets moves to the station's storage while docked.</summary>
        public static readonly Switch Surplus = Add("HomeFixes", "surplus", true, "多的搬去哨站");
        /// <summary>stationstock (P4, C9): the station's spares follow its machines and what this stay used, in batches, not one item a trip.</summary>
        public static readonly Switch StationStock = Add("HomeFixes", "stationstock", true, "哨站備品照機器和用量");
        /// <summary>stationtidy (P4): the station's items go to their storage homes; vanilla's cleanup stops spinning on items CWP refuses.</summary>
        public static readonly Switch StationTidy = Add("HomeFixes", "stationtidy", true, "哨站收納、原版收拾不空轉");
        /// <summary>summary (P4): one docked summary line (console and radio) when docking settles, on request and when the backlog empties.</summary>
        public static readonly Switch DockSummary = Add("HomeFixes", "summary", true, "停靠摘要");
        /// <summary>departure (P4): the departure recall also ends station jobs, and the readiness list names what the home loop could not fill.</summary>
        public static readonly Switch HomeDeparture = Add("HomeFixes", "departure", true, "離港前收工回船");
        /// <summary>surplusmargin (P4): items kept aboard above each target before the rest counts as surplus.</summary>
        public static readonly Number SurplusMargin = AddNumber("HomeFixes", "surplusmargin", 1f, 0f, 10f);
        /// <summary>
        /// handover (2.22.6.1 H4): a station carry handed to another bot keeps the new carrier's objective (the old holder's
        /// end puts away only its own pockets), a hand-over sets nothing aside, the offer leaves out what a player put down
        /// or holds (TakeGate), and the sub watch or the reactor warden (a tether) is never given a station carry. Off: 2.22.6.
        /// </summary>
        public static readonly Switch HarborHandover = Add("HomeFixes", "handover", true, "哨站搬運換手不砍新的人");

        // 2.22.7, from the 12-18 rounds (FIXPLAN-1218 §2, package F2: the harbor's canisters). Plain Fixes switches (off in a
        // cwp_board legacy round by themselves); false is the 2.22.7 path before these rounds.
        /// <summary>
        /// cleanupcrates (S7-7): a crate vanilla's cleanup empties (tag allowcleanup) is never a station carry's destination nor
        /// storage's crate overflow, and vanilla's cleanup of an item in such a crate whose home answer is that crate (or none)
        /// is refused at once. Off: 2.22.7 before these rounds.
        /// </summary>
        public static readonly Switch CleanupCrates = Add("HomeFixes", "cleanupcrates", true, "不往原版會清空的貨箱搬");
        /// <summary>
        /// stationcap (S7-8, canisters-6): surplus of a kind stops once the station holds the sub's own keep of it plus the
        /// station's own target. Off: surplus moves whatever the sub holds above its keep.
        /// </summary>
        public static readonly Switch StationCap = Add("HomeFixes", "stationcap", true, "哨站多的有上限");
        /// <summary>
        /// stationspares (S7-9): at a station with no working tank shelf, a tank taken out at 40 % or more is put away in the
        /// station as a spare (not handed to the empties), partly used spares are used first by a due swap there, and the
        /// departure top-up lowers its line to what lasts until the next swap after arrival. Off: 2.22.7 before these rounds.
        /// </summary>
        public static readonly Switch StationSpares = Add("HomeFixes", "stationspares", true, "哨站換下的半罐留著用");
        /// <summary>
        /// stationfuel (S7-10): a station fuel machine (an ethanol generator) empty with no station spare draws from what the
        /// sub holds above its keep (DrawNeed.Restock), and the bottle becomes the station's. Off: it waits for the spares carry.
        /// </summary>
        public static readonly Switch StationFuel = Add("HomeFixes", "stationfuel", true, "哨站發電機空了從船上拿");
        /// <summary>
        /// stationadvice (canisters-1, -5, -6): the docked summary's 「要你決定」 says how the station could refill its own tanks
        /// (link a tank shelf to an oxygen generator or intake), the station's empty welding fuel and liquid oxygen tanks
        /// (recycled only if carried aboard), its used-up single-use oxygen cells (decon bin) and its tanks far over target.
        /// Off: 2.22.7's 「要你決定」.
        /// </summary>
        public static readonly Switch StationAdvice = Add("HomeFixes", "stationadvice", true, "哨站空罐怎麼辦的建議");
        /// <summary>
        /// endtags (2.22.7, FIXPLAN-1218 analysis-b cold-3): a round that ends while still docked writes the saved origin tags
        /// (cwporigin_*, with &lt;Empties origintags&gt;) as the undock does, a thing a crew member carries counting as aboard
        /// (the crew starts the next round in the sub), so a station thing in a pocket or a sub thing left at the station keeps
        /// its origin into the next round (HomeScope.RoundEnding). Off: 2.22.6 (tags only at the undock).
        /// </summary>
        public static readonly Switch EndTags = Add("HomeFixes", "endtags", true, "停靠中換輪也記原處");
    }
}
