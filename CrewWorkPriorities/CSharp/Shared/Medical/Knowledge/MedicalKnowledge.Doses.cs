using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A dose that is still working (2.20.1). Vanilla's rescuer looks ten seconds ahead when it asks what a patient needs;
    /// a medicine that works over two minutes (another mod's pills against radiation: −0.75 a second for 120 s) has
    /// taken off 7 of 130 by then, so the bot gives the next dose two seconds later, and the next, until the bottle is
    /// empty, while four others wait for the same bottle. An item whose own lasting effect is running on the patient isn't
    /// given again while what is left of that effect covers everything on the patient it is for
    /// (<see cref="DoseCovers"/>, pure: down to the treatment threshold). Short effects (ten seconds and less) are left to
    /// vanilla's own look-ahead; Neurotrauma's drugs keep their markers (medical.xml given="…").
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>Vanilla's own look-ahead: effects with less than this left are its business.</summary>
        private const float VanillaAhead = 10f;

        /// <summary>The pure rule: what is left of the running doses brings the strength down to the threshold.</summary>
        internal static bool DoseCovers(float strength, float threshold, float remaining) => remaining > 0f && strength - remaining <= Math.Max(threshold, 0f);

        /// <summary>
        /// This item's own lasting effect is running on the patient and will deal with everything there it is for: not
        /// given again now.
        /// </summary>
        private static bool DoseRunning(Identifier item, CharacterHealth health)
        {
            if (!ItemPrefab.Prefabs.TryGet(item, out var prefab)) { return false; }
            var patient = health.Character;
            List<(Identifier Id, float Left)> running = null;
            foreach (var d in StatusEffect.DurationList)
            {
                if (d.Timer <= VanillaAhead || d.Entity is not Item source || source.Prefab != prefab || d.Parent.ReduceAffliction.Count == 0) { continue; }
                if (!d.Targets.Any(t => t == patient)) { continue; }
                foreach (var (id, amount) in d.Parent.ReduceAffliction) { (running ??= new List<(Identifier, float)>()).Add((id, amount * d.Timer)); }
            }
            if (running == null) { return false; }
            var all = health.GetAllAfflictions().Where(a => a.Strength > 0f && !a.Prefab.IsBuff).ToList();
            bool any = false;
            foreach (var a in all)
            {
                if (a.Strength < a.Prefab.TreatmentThreshold || !Treats(item, a)) { continue; }
                float left = 0f;
                foreach (var (id, amount) in running)
                {
                    if (id != a.Identifier && id != a.Prefab.AfflictionType) { continue; }
                    // Vanilla shares one reduction among everything it matches.
                    int shared = Math.Max(1, all.Count(o => o.Identifier == id || o.Prefab.AfflictionType == id));
                    left += amount / shared;
                }
                if (!DoseCovers(a.Strength, a.Prefab.TreatmentThreshold, left)) { return false; }
                any = true;
            }
            return any;
        }
    }
}
