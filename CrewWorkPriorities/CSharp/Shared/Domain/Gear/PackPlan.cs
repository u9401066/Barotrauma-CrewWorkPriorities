// 2.26.2: two crewmates swap their bags. Pure: BCL only.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Which stack goes where when a bag's contents move into another bag: all of them find a place, or none moves.</summary>
    internal static class PackPlan
    {
        /// <summary>
        /// The place of each stack (one stack a place, an earlier place first; a stack that fits few places gets one before those
        /// that fit many: augmenting paths), or null when not everything fits.
        /// </summary>
        public static int[] Fit(int stacks, int places, Func<int, int, bool> fits)
        {
            var holder = new int[places];
            Array.Fill(holder, -1);
            for (int s = 0; s < stacks; s++)
            {
                if (!Place(s, places, fits, holder, new HashSet<int>())) { return null; }
            }
            var placeOf = new int[stacks];
            for (int p = 0; p < places; p++)
            {
                if (holder[p] >= 0) { placeOf[holder[p]] = p; }
            }
            return placeOf;
        }

        /// <summary>Finds a place for the stack: a free one, else one whose stack can go elsewhere.</summary>
        private static bool Place(int stack, int places, Func<int, int, bool> fits, int[] holder, HashSet<int> asked)
        {
            for (int p = 0; p < places; p++)
            {
                if (holder[p] >= 0 || asked.Contains(p) || !fits(stack, p)) { continue; }
                holder[p] = stack;
                return true;
            }
            for (int p = 0; p < places; p++)
            {
                if (holder[p] < 0 || !fits(stack, p) || !asked.Add(p) || !Place(holder[p], places, fits, holder, asked)) { continue; }
                holder[p] = stack;
                return true;
            }
            return false;
        }
    }
}
