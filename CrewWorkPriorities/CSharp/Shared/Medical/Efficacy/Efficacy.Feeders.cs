using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1 醫療 hotfix: what keeps coming back is no verdict on the item. 12-09: the latex burns rose by the next
    /// contamination as fast as the ointment took them off, the learner saw "no drop" and could have given up on the one
    /// thing aboard that works (the burn isn't watched, so there was no trend to judge against, and a new hit counted only
    /// from 2 a second). A dose's result says nothing (<c>Hit</c>) while the patient carries what adds the affliction
    /// (<see cref="Feeders"/>: the contamination adds the latex burn), or when an affliction that never heals by itself
    /// rose by 0.5 between two samples.
    /// </summary>
    internal static partial class Efficacy
    {
        /// <summary>Per affliction: the afflictions whose own effects add it (built once a round, when first needed).</summary>
        private static readonly Dictionary<Identifier, HashSet<Identifier>> feeders = new Dictionary<Identifier, HashSet<Identifier>>();
        private static bool feedersBuilt;

        /// <summary>The afflictions whose stages or periodic effects add this one (scp_igniscontamination → scp_firelatexburn).</summary>
        private static IReadOnlyCollection<Identifier> Feeders(Identifier affliction)
        {
            if (!feedersBuilt)
            {
                feedersBuilt = true;
                feeders.Clear();
                foreach (var p in AfflictionPrefab.Prefabs)
                {
                    var effects = p.Effects.SelectMany(e => e.StatusEffects).Concat(p.PeriodicEffects.SelectMany(e => e.StatusEffects));
                    foreach (var added in effects.SelectMany(se => se.Afflictions).Where(a => a?.Prefab != null && a.Strength > 0f && a.Prefab != p))
                    {
                        if (!feeders.TryGetValue(added.Identifier, out var set)) { feeders[added.Identifier] = set = new HashSet<Identifier>(); }
                        set.Add(p.Identifier);
                    }
                }
            }
            return feeders.TryGetValue(affliction, out var found) ? found : (IReadOnlyCollection<Identifier>)System.Array.Empty<Identifier>();
        }

        /// <summary>
        /// The cause is still at work: the patient carries something that adds it, or it never heals by itself (not
        /// Neurotrauma's, which its code works out) and rose since the last sample.
        /// </summary>
        private static bool StillFed(Dose d, CharacterHealth health, float level)
        {
            foreach (var cause in Feeders(d.Affliction))
            {
                if (health.GetAfflictionStrengthByIdentifier(cause, allowLimbAfflictions: true) > 0f) { return true; }
            }
            return level - d.Last >= 0.5f && AfflictionPrefab.Prefabs.TryGet(d.Affliction, out var prefab) && Derivation.HealsBelow(prefab) <= 0f &&
                NtBridge.Affliction(d.Affliction.Value) == null; // null without its assembly (2.22.10, §3.10)
        }

        /// <summary>A new round: the afflictions' effects are loaded again, and the log of applications starts over.</summary>
        private static void ResetFeeders()
        {
            feeders.Clear();
            feedersBuilt = false;
            applied.Clear();
        }

        /// <summary>One application by a managed bot, for the self-test (MedicineSmoke S4).</summary>
        internal readonly struct Applied
        {
            public readonly Character User, Patient;
            public readonly Identifier Item, Affliction;
            /// <summary>The limb health it was given on, and the one the affliction is on (-1: none).</summary>
            public readonly int GivenIndex, AfflictionIndex;

            public Applied(Character user, Character patient, Identifier item, Identifier affliction, int given, int at) =>
                (User, Patient, Item, Affliction, GivenIndex, AfflictionIndex) = (user, patient, item, affliction, given, at);
        }

        /// <summary>The last applications this round (at most <see cref="AppliedKept"/>).</summary>
        private static readonly List<Applied> applied = new List<Applied>();
        private const int AppliedKept = 200;

        /// <summary>The last applications this round, oldest first.</summary>
        internal static IReadOnlyList<Applied> AppliedLog => applied;

        /// <summary>Notes an application (the affliction it was for, where it went and where that affliction is).</summary>
        private static void Record(Character user, Character patient, Identifier item, Affliction a, Limb limb)
        {
            if (applied.Count >= AppliedKept) { applied.RemoveAt(0); }
            int at = a.Prefab.LimbSpecific ? patient.CharacterHealth.GetAfflictionLimb(a)?.HealthIndex ?? -1 : -1;
            applied.Add(new Applied(user, patient, item, a.Identifier, limb?.HealthIndex ?? -1, at));
        }
    }
}
