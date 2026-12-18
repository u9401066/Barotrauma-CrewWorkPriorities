// 2.22.8 K4 (SPEC-2.22.8 §3.6, §10.3 認領 b; ARCHITECTURE 2.22.8 seal). The claim API counts its callers by source this round, and apart the
// claims made while that source's 2.22.8 board path was on (the path's own switch latched for the round and its board
// deciding), which the self-check expects to be none: weldboard (errands 11 and 17: WeldReach.OnBoard), helpboard (19
// Teamwork's non-medical kinds, 18 the sortie), survey (22: Investigation.OnBoard), doorboard (23: DoorIntents.BoardDecides),
// reactorowner (28: declared by its owner through BoardPath, since lint A8 keeps the errand's name in DamageControl/Reactor/).
using Barotrauma;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K4, 認領 b): the claim API's counts by source this round.</summary>
    internal static partial class RosterSweep
    {
        /// <summary>The counters' size (ErrandSource values are below it).</summary>
        private const int SourceSlots = 64;
        /// <summary>Claims this round by source (Claim's calls, whatever the board answered).</summary>
        private static readonly int[] claimsBy = new int[SourceSlots];
        /// <summary>Claims this round by source made while the source's 2.22.8 board path was on (the self-check's violations).</summary>
        private static readonly int[] claimsOnBoardBy = new int[SourceSlots];
        /// <summary>The level the counts belong to (a new round starts them over).</summary>
        private static Level countsOf;

        /// <summary>Claims of <paramref name="source"/> this round.</summary>
        internal static int ClaimsThisRound(ErrandSource source)
        {
            FreshCounts();
            int i = (int)source;
            return i >= 0 && i < SourceSlots ? claimsBy[i] : 0;
        }

        /// <summary>Claims of <paramref name="source"/> this round made while its 2.22.8 board path was on (0: the 認領 b check holds).</summary>
        internal static int ClaimsOnBoard(ErrandSource source)
        {
            FreshCounts();
            int i = (int)source;
            return i >= 0 && i < SourceSlots ? claimsOnBoardBy[i] : 0;
        }

        /// <summary>認領 (b) in words: "船外焊補 2、協作 1" (the sources with claims made while their board path was on; "" none).</summary>
        internal static string ClaimsOnBoardLine()
        {
            FreshCounts();
            StringBuilder sb = null;
            for (int i = 0; i < SourceSlots; i++)
            {
                if (claimsOnBoardBy[i] == 0) { continue; }
                (sb ??= new StringBuilder()).Append(sb.Length > 0 ? "、" : "").Append(((ErrandSource)i).ToString()).Append(' ').Append(claimsOnBoardBy[i]);
            }
            return sb?.ToString() ?? "";
        }

        /// <summary>Counts one call of the claim API (from Claim, before the board's answer). No allocation.</summary>
        private static void CountClaim(ErrandSource source)
        {
            FreshCounts();
            int i = (int)source;
            if (i < 0 || i >= SourceSlots) { return; }
            claimsBy[i]++;
            if (BoardPathOn(source)) { claimsOnBoardBy[i]++; }
        }

        /// <summary>The source's 2.22.8 board path is on now (its claim should no longer be made).</summary>
        private static bool BoardPathOn(ErrandSource source) => source switch
        {
            ErrandSource.Foam or ErrandSource.OutsideWeld => WeldReach.OnBoard,
            ErrandSource.Teamwork => Teamwork.HelpClaimOnBoard,
            ErrandSource.Sortie => Escort.SortieOnBoard,
            ErrandSource.Investigation => Investigation.OnBoard,
            ErrandSource.DoorPatrol => DoorIntents.BoardDecides,
            _ => OwnerPathOn(source),
        };

        /// <summary>
        /// Board paths an owner outside K4's sources declares for itself (<see cref="BoardPath"/>; the reactor owner's rod
        /// errand 28, whose name lint A8 keeps in DamageControl/Reactor/). Null: none declared (its claims never count as violations).
        /// </summary>
        private static readonly System.Func<bool>[] ownerPaths = new System.Func<bool>[SourceSlots];

        /// <summary>
        /// Declares <paramref name="on"/> as <paramref name="source"/>'s 2.22.8 board path (true: a claim of that source now is
        /// a 認領 (b) violation). Called once by the owner (K3: the reactor owner for its rod errand); a later call replaces it.
        /// </summary>
        internal static void BoardPath(ErrandSource source, System.Func<bool> on)
        {
            int i = (int)source;
            if (i >= 0 && i < SourceSlots) { ownerPaths[i] = on; }
        }

        /// <summary>A declared owner's board path is on (false: none declared, or it is off).</summary>
        private static bool OwnerPathOn(ErrandSource source)
        {
            int i = (int)source;
            return i >= 0 && i < SourceSlots && ownerPaths[i] is System.Func<bool> on && on();
        }

        /// <summary>A new round (another level loaded) starts the counts over.</summary>
        private static void FreshCounts()
        {
            var level = Level.Loaded;
            if (ReferenceEquals(level, countsOf)) { return; }
            countsOf = level;
            System.Array.Clear(claimsBy, 0, SourceSlots);
            System.Array.Clear(claimsOnBoardBy, 0, SourceSlots);
        }
    }
}
