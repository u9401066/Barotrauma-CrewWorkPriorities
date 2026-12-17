// 2.22.2 (K2, SPEC-2.22.2-ADDENDUM §5, §22). Pure: BCL and Domain types only, no game type, no clock. The layered solve's
// options for one matrix, and the holders' grace.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// How one matrix of the layered solve differs from the base's: the floor bid in its layer's unit (lives in the Life and
    /// Ship layers, points in Rest), the offers whose holder is in its grace, and the marginal shares of a team's slots.
    /// <see cref="Base"/> builds the base matrix exactly.
    /// </summary>
    internal readonly struct MatrixOptions
    {
        /// <summary>The least a drafted cell is worth.</summary>
        public readonly float FloorBid;
        /// <summary>Keys whose holder's own cell is blocked but still inside its grace (null: none).</summary>
        public readonly ICollection<WorkKey> Graced;
        /// <summary>The weights of the team shares (null: every slot at its full bid, as the base).</summary>
        public readonly Weights Shares;

        /// <summary>Options.</summary>
        public MatrixOptions(float floorBid, ICollection<WorkKey> graced, Weights shares)
        {
            FloorBid = floorBid;
            Graced = graced;
            Shares = shares;
        }

        /// <summary>The base matrix: the 2.21 floor bid, no grace, no team shares.</summary>
        public static MatrixOptions Base => new MatrixOptions(ClearingMatrix.FloorBid, null, null);

        /// <summary>A slot's value: the bid, times the slot's HandShare for a team's second and third hand (§5; a negative bid is kept).</summary>
        public float Share(float bid, int slot) => Shares == null || slot <= 0 || bid <= 0f ? bid : bid * Shares.HandShare(slot);
    }

    /// <summary>The holders' grace (2.22.2 §22 fix 2).</summary>
    internal sealed partial class ClearingMatrix
    {
        /// <summary>
        /// For each offer in <see cref="MatrixOptions.Graced"/> that is not an emergency and has a holder: every other bot's
        /// open cell is closed as <see cref="Block.Held"/> (the holder's own cell stays as it is: blocked, so it is not granted
        /// again, and its lease runs on by its own rules). An emergency never waits (as the tenure keep).
        /// </summary>
        private void Grace(MatrixOptions options)
        {
            if (options.Graced == null || options.Graced.Count == 0) { return; }
            for (int o = 0; o < Offers.Length; o++)
            {
                if (Holders[o].Count == 0 || LeaseRules.Emergency(Offers[o]) || !options.Graced.Contains(Offers[o].Key)) { continue; }
                for (int r = 0; r < Members.Length; r++)
                {
                    if (Why[r, o] == Block.None && !Holders[o].Contains(Members[r])) { Why[r, o] = Block.Held; }
                }
            }
        }
    }
}
