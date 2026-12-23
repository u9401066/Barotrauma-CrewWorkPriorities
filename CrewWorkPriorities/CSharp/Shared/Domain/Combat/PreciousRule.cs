// 2.26.0 (<PreciousRounds>; the owner, 12-23: bots shoot small fry with alien ammunition): the numbers of "too good for small fry". What
// a round is made of and costs is read by Combat/Turrets/PreciousRounds.
namespace CrewWorkPriorities
{
    /// <summary>Which turret rounds are precious, and where a search for ammunition ranks them, on plain numbers (2.26.0).</summary>
    internal static class PreciousRule
    {
        /// <summary>
        /// Shot for shot at least this many times the price of the gun's plain round: above the dearest ordinary box (a piercing
        /// coilgun box, 3.5 times), below the game's own alien shell (4.3 times).
        /// </summary>
        internal const float Times = 4f;
        /// <summary>...and the box or shell itself costs at least this much (marks): a cheap one isn't worth keeping.</summary>
        internal const float LeastPrice = 250f;
        /// <summary>
        /// At this rank and below the author holds the round back himself (vanilla's rope shell 0.5, nuclear shells and EMP cells 0.2): it
        /// is no plain round, and keeps its place behind the better ones.
        /// </summary>
        internal const float HeldBack = 0.5f;
        /// <summary>A round to be kept ranks behind any other, however far away that one lies; among the kept ones the author's order stays.</summary>
        private const float Last = 0.001f;
        /// <summary>With a target that is worth it, the walk no longer decides between a round its author calls better and a plain one.</summary>
        private const float FirstOfAll = 10f;

        /// <summary>
        /// Too good for small fry: it takes alien material to make (<paramref name="alienMade"/>), or it costs as much as a round that
        /// does. <paramref name="price"/>: the box or shell; <paramref name="perShot"/>, <paramref name="plainPerShot"/>: for the same
        /// share of a box, it and the cheapest round of the same gun anybody can make (0: there is none to compare with).
        /// </summary>
        internal static bool IsPrecious(bool alienMade, float price, float perShot, float plainPerShot) =>
            alienMade || (price >= LeastPrice && plainPerShot > 0f && perShot >= Times * plainPerShot);

        /// <summary>
        /// What the author's rank (vanilla's BotPriority, <paramref name="rank"/>) is multiplied by when somebody looks for a round.
        /// Nothing worth it out there: 1 for plain rounds, almost nothing for precious ones and those held back. Something worth it:
        /// the author's order, a precious round he calls better than a plain one first.
        /// </summary>
        internal static float Share(bool precious, float rank, bool worth) =>
            worth ? (Better(precious, rank) ? FirstOfAll : 1f) : precious || rank <= HeldBack ? Last : 1f;

        /// <summary>A precious round its author ranks above the plain ones: what is brought when something worth it shows up.</summary>
        internal static bool Better(bool precious, float rank) => precious && rank > 1f;
    }
}
