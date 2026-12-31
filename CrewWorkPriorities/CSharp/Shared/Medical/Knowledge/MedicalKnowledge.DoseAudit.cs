using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.8 (K6, FIXPLAN-1218 §3.3 8M-1, 8M-2, 8M-8): what the dose log and its checks read of medical.xml's own rows. A
    /// dose is judged against the rows for its item and the affliction it was given for (IntendedFor), as they stand just
    /// before the item acts: the same rules first aid uses to pick it, so a row that stood open never makes a check fire.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>How the item's own rows for an affliction stand at one place, best first (NoRow: none to judge by).</summary>
        internal enum DoseStand
        {
            /// <summary>A row may be used there now.</summary>
            Open,
            /// <summary>Only after another step (what a row requires is not there).</summary>
            Step,
            /// <summary>Given already and still working (a row's given marker is there).</summary>
            Given,
            /// <summary>Ruled out by what is there (a row's forbids).</summary>
            Forbidden,
            /// <summary>Too little of the affliction yet (below the rows' from).</summary>
            Early,
            /// <summary>Too much of it for the rows (above their upto).</summary>
            Late,
            /// <summary>Nothing for it there (ifany).</summary>
            Needless,
            /// <summary>Not for this limb.</summary>
            Elsewhere,
            /// <summary>No row of medical.xml or Neurotrauma's tables for the pair (the item's own declaration, or a step).</summary>
            NoRow,
        }

        /// <summary>
        /// How the item's rows for this affliction stand on <paramref name="limb"/> (the limb as vanilla gave it), the best
        /// of them; <paramref name="what"/> names the missing, given or forbidding states or the threshold, for the check line.
        /// A step towards the affliction (the bandage before the cast) is judged as such: NoRow.
        /// </summary>
        internal static DoseStand StandOfDose(Identifier item, Affliction a, CharacterHealth health, Limb limb, Character user, out string what)
        {
            what = null;
            if (a == null || health == null) { return DoseStand.NoRow; }
            Build();
            if (Of(a.Identifier) is not Condition c || IsStep(item, a, health, user)) { return DoseStand.NoRow; }
            var on = Present(health, limb).ToList();
            var best = DoseStand.NoRow;
            Remedy row = null;
            foreach (var r in c.Remedies)
            {
                if (r.Item != item || r.Source == Source.Declared || r.Effect <= 0f) { continue; }
                var s = TooLate(r, health) ? DoseStand.Late : !Enough(r, health) ? DoseStand.Early : FitAt(r, on, limb?.type, health) switch
                {
                    Fit.Open => DoseStand.Open,
                    Fit.Step => DoseStand.Step,
                    Fit.Given => DoseStand.Given,
                    Fit.Forbidden => DoseStand.Forbidden,
                    Fit.Needless => DoseStand.Needless,
                    _ => DoseStand.Elsewhere,
                };
                if (s < best) { (best, row) = (s, r); }
                if (best == DoseStand.Open) { break; }
            }
            // A tie between expired rows must name the last limit, regardless of their order in the package.
            if (best == DoseStand.Late) { row = ExpiredLimit(c.Remedies, row, Strength(health, row.For)); }
            what = best switch
            {
                DoseStand.Step => string.Join("、", Split(row.Requires).Where(id => !on.Any(x => x.Identifier == id)).Select(Name)),
                DoseStand.Given => string.Join("、", Split(row.Given).Where(id => row.GivenAnywhere ? Strength(health, id) > 0f : on.Any(x => x.Identifier == id)).Select(Name)),
                DoseStand.Forbidden => ForbiddenNames(row, health),
                DoseStand.Early => $"{a.Prefab.Name.Value}不到 {row.From:0}",
                DoseStand.Late when row != null => $"{a.Prefab.Name.Value}超過 {row.UpTo:0}",
                _ => null,
            };
            return best;
        }

        /// <summary>
        /// 8M-8 (&lt;CareFixes bloodfit&gt;): "not yet" with the threshold, when every row of the item for the affliction waits
        /// for more of it (「現在不用（失血不到 40）」) or is past its upto; null otherwise (the finding's own words stand).
        /// A held dose is blocked by the patient's condition even if there is none left on board.
        /// </summary>
        internal static string NotYet(Identifier item, Affliction a, CharacterHealth health, out bool held)
        {
            held = false;
            if (a == null || health == null) { return null; }
            var limb = a.Prefab.LimbSpecific ? health.GetAfflictionLimb(a) : null;
            var stand = StandOfDose(item, a, health, limb, null, out string what);
            held = stand is DoseStand.Given or DoseStand.Forbidden or DoseStand.Early or DoseStand.Late or DoseStand.Needless or DoseStand.Elsewhere;
            return stand is DoseStand.Early or DoseStand.Late && what != null ? $"現在不用（{what}）" : null;
        }

        /// <summary>
        /// The skill a dose is checked against (8M-1's 要求): the highest skill check of the item's rows for the affliction
        /// ("medical:40"), else <see cref="Identifier.Empty"/> and 0.
        /// </summary>
        internal static float RowSkill(Identifier item, Identifier affliction, out Identifier skill)
        {
            skill = Identifier.Empty;
            float best = 0f;
            if (Of(affliction) is not Condition c) { return 0f; }
            foreach (var r in c.Remedies)
            {
                if (r.Item != item || r.Source == Source.Declared || !SkillCheck(r, out var s, out float level) || level <= best) { continue; }
                (skill, best) = (s, level);
            }
            return best;
        }

        /// <summary>The strength of an affliction on this limb (by limb health, as vanilla matches it) or on no limb (0: none).</summary>
        internal static float StrengthAt(CharacterHealth health, Identifier id, Limb limb)
        {
            float best = 0f;
            foreach (var a in health.GetAllAfflictions())
            {
                if (a.Identifier != id || a.Strength <= best) { continue; }
                if (limb != null && a.Prefab.LimbSpecific && health.GetAfflictionLimb(a)?.HealthIndex != limb.HealthIndex) { continue; }
                best = a.Strength;
            }
            return best;
        }

        /// <summary>"medical:40" as the dose line says it ("醫療"), the id otherwise.</summary>
        internal static string SkillWord(Identifier skill) =>
            skill.IsEmpty || skill == Tags.MedicalSkill ? "醫療" : skill == "surgery" ? "手術" : skill.Value;

        /// <summary>
        /// 8M-7 (&lt;CareFixes castbandage&gt;): the sum of what an item declares it treats (its positive SuitableTreatment
        /// values): a plain bandage treats less than Plastiseal, which also covers burns.
        /// </summary>
        private static float Breadth(Identifier item)
        {
            if (breadth.TryGetValue(item, out float known)) { return known; }
            float sum = 0f;
            if (ItemPrefab.Prefabs.TryGet(item, out var prefab) && ItemCatalog.Of(prefab) is ItemFacts facts)
            {
                foreach (var v in facts.Treats.Values) { if (v > 0f) { sum += v; } }
            }
            if (breadth.Count > 256) { breadth.Clear(); }
            return breadth[item] = sum;
        }

        private static readonly Dictionary<Identifier, float> breadth = new Dictionary<Identifier, float>();
        private static readonly Identifier BandagedState = "bandaged".ToIdentifier();

        /// <summary>
        /// 8M-7: a plainer maker of the same state (Neurotrauma's bandaged: antibleeding1 before antibleeding2) is allowed and
        /// can be had by this user, so the broader one is not offered as the step (the plan then says 「先用繃帶，再用石膏」).
        /// Only for the bandage before a cast (the state "bandaged"); nothing aboard of the plainer kind: the broader one stays.
        /// </summary>
        private static bool PlainerAt(Remedy maker, Identifier state, List<Remedy> makers, Character user, CharacterHealth health, Limb place)
        {
            if (!Fixes.CareCastBandage.On || state != BandagedState) { return false; }
            float mine = Breadth(maker.Item);
            foreach (var q in makers)
            {
                if (q.Item == maker.Item || Breadth(q.Item) >= mine || !MakerAllowed(q, user, health, place)) { continue; }
                if (Stocked(q.Item, user, health.Character)) { return true; }
            }
            return false;
        }
    }
}
