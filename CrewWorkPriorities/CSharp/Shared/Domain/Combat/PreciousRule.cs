// 2.26.0 (<PreciousRounds>; the owner, 12-23: bots shoot small fry with alien ammunition): the numbers of "too good for small fry". What
// a round is made of, costs and does is read by Combat/Turrets/PreciousRounds.
using System;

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
        /// <summary>
        /// A burst this wide (px) is a nuclear one, and dangerous to our own boat: vanilla's reaches 2,000, the mods' up to 12,500; the widest
        /// of all other rounds of the 77 mods 750. Without a rank from its author it gets vanilla's for its own (<see cref="NuclearRank"/>).
        /// </summary>
        internal const float NuclearBurst = 1000f;
        private const float NuclearRank = 0.2f;
        /// <summary>Without a rank from its author, a precious round that hits at least this many times as hard as the plain one is the better one.</summary>
        private const float Harder = 1.1f;
        /// <summary>A round to be kept ranks behind any other; among the kept ones the author's order stays.</summary>
        private const float Last = 0.001f;
        /// <summary>A round in another gun's loader comes after every other one, and only for a gun that has none (<see cref="FromOtherGun"/>).</summary>
        private const float Others = 0.000001f;
        /// <summary>With a target that is worth it and a gun that still shoots, the walk no longer decides between a better round and a plain one.</summary>
        private const float FirstOfAll = 10f;
        /// <summary>
        /// Vanilla's rank of its own good rounds (alien shell, physicorium boxes). With a target that is worth it and a gun with nothing
        /// left, every better round counts this much against the walk: a plain one next to the gun beats a good one at the other end.
        /// </summary>
        private const float GoodRank = 1.5f;
        /// <summary>
        /// For a gun that runs dry in a fight the nearest round counts, and the plain one only while it costs no more than about 10 m of
        /// extra walk (vanilla's rank falls by a tenth per 10 m; a deck up or down counts five times).
        /// </summary>
        private const float NextTo = 0.9f;

        /// <summary>What the gun needs when somebody looks for a round for it.</summary>
        internal enum Moment
        {
            /// <summary>It is empty and nobody shoots, or nothing plainer is aboard: plain rounds first, the kept ones after all.</summary>
            Quiet,
            /// <summary>It still shoots, and something plainer is in it or aboard: no kept round for now.</summary>
            Shooting,
            /// <summary>A fight, and it is empty or at its last shell: the nearest round (killing what threatens us comes before saving).</summary>
            Dry,
            /// <summary>Something out there is worth the good rounds, and the gun still shoots: a better one, wherever it lies.</summary>
            Worth,
            /// <summary>Something out there is worth them, and the gun is empty or at its last shell: a better one, unless the walk is long.</summary>
            WorthDry
        }

        /// <summary>
        /// Too good for small fry: it takes alien material to make (<paramref name="alienMade"/>), or it costs as much as a round that
        /// does. <paramref name="price"/>: the box or shell; <paramref name="perShot"/>, <paramref name="plainPerShot"/>: for the same
        /// share of a box, it and the cheapest round of the same gun anybody can make (0: there is none to compare with).
        /// </summary>
        internal static bool IsPrecious(bool alienMade, float price, float perShot, float plainPerShot) =>
            alienMade || (price >= LeastPrice && plainPerShot > 0f && perShot >= Times * plainPerShot);

        /// <summary>Held back: by its author's <paramref name="rank"/> (vanilla's BotPriority), or by its burst when he gave it none.</summary>
        internal static bool IsHeldBack(float rank, float burst) => rank <= HeldBack || (rank <= 1f && burst >= NuclearBurst);

        /// <summary>
        /// A precious round to bring when something worth it shows up: its author ranks it above the plain ones, or he gave it no rank and
        /// it hits harder than the plain one (<paramref name="hit"/>, <paramref name="plainHit"/>; 0: not known).
        /// </summary>
        internal static bool IsBetter(bool precious, bool heldBack, float rank, float hit, float plainHit) =>
            precious && !heldBack && (rank > 1f || (plainHit > 0f && hit >= Harder * plainHit));

        /// <summary>The same for a round in another gun's loader: whatever is out there, no gun is emptied for one that still shoots.</summary>
        internal static float FromOtherGun(Moment now) => now is Moment.Shooting or Moment.Worth ? 0f : Others;

        /// <summary>What the author's <paramref name="rank"/> is multiplied by when somebody looks for a round (0: not taken).</summary>
        internal static float Share(bool precious, bool better, bool heldBack, float rank, Moment now)
        {
            if (now is Moment.Worth or Moment.WorthDry)
            {
                if (better) { return now == Moment.Worth ? FirstOfAll : Math.Max(1f, GoodRank / rank); }
                return heldBack && rank > HeldBack ? NuclearRank / rank : 1f;
            }
            if (now == Moment.Shooting && (precious || heldBack)) { return 0f; }
            if (heldBack) { return Last; }
            return !precious ? 1f : now == Moment.Dry ? NextTo / Math.Max(rank, 1f) : Last;
        }
    }
}
