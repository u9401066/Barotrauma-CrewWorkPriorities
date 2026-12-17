// contract 2.22.1 (base commit). Owner after fan-out: P2 player requests (fills Judge and May to SPEC §5.6; the signatures
// and the delegates are frozen). Callers: P3's takers (Fabrication's output clearing, MedicalCrafting, the stock jobs), P4's
// (Storage, the station's tidying, the surplus), P2's own deliveries. The delegates are wired in App/Wiring.cs.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 不拿玩家的東西 (SPEC §5.6): the one game-side gate every home taker asks before a bot takes an item. It gathers the
    /// facts (TakeFacts) from the game and the delegates below and asks PlayerFirstRule; a refusal is one journal line per
    /// item and taker. Off (&lt;HomeFixes playerfirst="false"&gt;, a cwp_board legacy round, away from home) it always allows.
    /// </summary>
    internal static class TakeGate
    {
        /// <summary>A human player moved or put down the item within the seconds given (wired: Ownership.PlayerTouchedWithin).</summary>
        public static Func<Item, double, bool> PlayerMovedWithin = (item, seconds) => false;

        /// <summary>The item is the output of a fabricator or deconstructor run a human player started (wired by P2/P3: Fabrication's records).</summary>
        public static Func<Item, bool> PlayerMade = item => false;

        /// <summary>The item lies in the designated deconstruct bin (wired by P3: DeconBins.Holds).</summary>
        public static Func<Item, bool> InDeconBin = item => false;

        /// <summary>
        /// Whether a bot may take the item now, and why not. <paramref name="forPlayer"/>: the player the item is being
        /// brought to (their own request lifts the time hold only). <paramref name="forDeconBin"/>: the bin's own job.
        /// Contract stub: always Free until P2 fills it.
        /// </summary>
        public static PlayerFirstVerdict Judge(Item item, Character forPlayer = null, bool forDeconBin = false) => PlayerFirstVerdict.Free;

        /// <summary>
        /// The takers' question: true when <paramref name="bot"/> may take <paramref name="item"/>; a refusal is journaled
        /// once per item and <paramref name="mechanism"/> (Audit.Mechanism's words). Contract stub: always true.
        /// </summary>
        public static bool May(Item item, Character bot, string mechanism, Character forPlayer = null) => true;
    }
}
