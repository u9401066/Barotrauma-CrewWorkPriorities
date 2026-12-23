using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// When an entry of medical.xml (or one Neurotrauma tells) may be used on a patient: on the right limb, only where
    /// something it is needed for is (ifany: a dirty bandage on a wound), with what has to be there first, not while what
    /// shows it was given is there (a drug still working, a cast on; givenanywhere: on any limb) and never with
    /// what it mustn't meet (streptokinase and a stroke), all seen on that limb, buffs included (Neurotrauma's
    /// "bandaged" under a cast), plus what is on no limb (a stasis bag); with no limb given, on some limb where it would
    /// go. An entry whose failed check wastes the item or hurts (a cast, a wrench) only for someone with the whole skill,
    /// or the lower one while what eases it is there (a painkiller before the wrench). An item that
    /// declares a treatment of its own for something there is never blocked by another affliction's entry (suture for a
    /// plain cut, though the stroke's entry needs an opened skull). Vanilla's rescuer also scores an item for one
    /// affliction by that affliction's suitability alone, so that score only counts an entry whose conditions hold on the
    /// patient just asked about; CWP's own look-ups (<see cref="Lookup"/>) never change which patient that is.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>The patient (and limb) a managed rescuer just asked vanilla about, for <see cref="SuitabilityPostfix"/>.</summary>
        private static ref (Character User, CharacterHealth Health, Limb Limb, double At) asked => ref Mine.asked;
        /// <summary>Inside one of CWP's own look-ups (<see cref="Lookup"/>): what it asks isn't what vanilla picks for next.</summary>
        private static ref int lookingUp => ref Mine.lookingUp;
        /// <summary>2.22.6 K2: inside one of CWP's own look-ups now (the memo of the suitable treatments keys on it: <see cref="Asked"/> does nothing then).</summary>
        internal static bool LookingUp => lookingUp > 0;

        /// <summary>
        /// From <see cref="FirstAidRules.CriticalTreatmentPostfix"/>, after everything that asks again inside it: vanilla's
        /// rescuer scores each item for one affliction right after asking about that affliction's limb. CWP's own look-ups
        /// (the rescue gate's "anything to give?", the reports) leave it as it was.
        /// </summary>
        internal static void Asked(Character user, CharacterHealth health, Limb limb)
        {
            if (lookingUp > 0) { return; }
            asked = (user, health, limb, GameClock.Now);
        }

        /// <summary>For the test harness: the patient the next item score is for.</summary>
        internal static CharacterHealth AskedHealth => asked.At == GameClock.Now ? asked.Health : null;

        /// <summary>
        /// What vanilla would consider using (asked as its rescuer asks, with this user's filters), for CWP's own decisions
        /// and reports. Vanilla reads the patient it scores items for from its own question right before (only
        /// AIObjectiveRescue.GiveTreatment and SelfAid score items, each right after asking), and a look-up like this one,
        /// from the target check for some other patient, never runs in between; it still doesn't change that patient, so
        /// nothing that runs between the two can mix them up.
        /// </summary>
        internal static void Lookup(CharacterHealth health, Dictionary<Identifier, float> into, Character user, Limb limb, float predictFutureDuration = 0f)
        {
            lookingUp++;
            try
            {
                health.GetSuitableTreatments(into, user, limb, ignoreHiddenAfflictions: false, checkTreatmentThreshold: true, checkTreatmentSuggestionThreshold: false,
                    predictFutureDuration: predictFutureDuration);
            }
            finally { lookingUp--; }
        }

        /// <summary>
        /// The patient that item is being scored for now, or null: the rescuer's item, or the patient's own when the patient
        /// is down (vanilla only takes from a patient who can't treat anyone else).
        /// </summary>
        private static CharacterHealth AskedAbout(Item item)
        {
            if (asked.Health == null || asked.At != GameClock.Now || asked.Health.Character == null) { return null; }
            var owner = item.GetRootInventoryOwner();
            return owner != null && (owner == asked.User || (owner == asked.Health.Character && asked.Health.Character.IsIncapacitated)) ? asked.Health : null;
        }

        /// <summary>
        /// CWP's own entries for the item against this affliction: the best effect among those whose conditions hold on
        /// this patient there (no patient: the best of them, whatever the conditions).
        /// </summary>
        internal static float OwnEffect(AfflictionPrefab prefab, Identifier item, CharacterHealth health, Limb limb)
        {
            if (Of(prefab.Identifier) is not Condition c) { return 0f; }
            float best = 0f;
            List<Affliction> on = null;
            foreach (var r in c.Remedies)
            {
                if (r.Source == Source.Declared || r.Item != item || r.Effect <= best) { continue; }
                if (health != null && !Holds(r, health, on ??= Present(health, limb).ToList(), limb)) { continue; }
                best = r.Effect;
            }
            return best;
        }

        /// <summary>
        /// The afflictions on this limb (all of them when no limb is given), buffs included, and those on no limb. Matched
        /// by limb health, as vanilla does (an arm's limbs share one).
        /// </summary>
        private static IEnumerable<Affliction> Present(CharacterHealth health, Limb limb) =>
            health.GetAllAfflictions().Where(a => a.Strength > 0f &&
                (limb == null || !a.Prefab.LimbSpecific || health.GetAfflictionLimb(a)?.HealthIndex == limb.HealthIndex));

        /// <summary>
        /// How an entry stands at one place, best first: usable; usable once what it requires is there (another step
        /// first); given already and still working; not needed there (none of its &lt;ifany&gt;); not with what is there;
        /// not for that limb.
        /// </summary>
        private enum Fit { Open, Step, Given, Needless, Forbidden, Elsewhere }

        /// <summary>
        /// How the entry stands there (<paramref name="on"/>: what is there; <paramref name="health"/>: the whole patient,
        /// for what is given anywhere).
        /// </summary>
        private static Fit FitAt(Remedy r, List<Affliction> on, LimbType? where, CharacterHealth health)
        {
            if (r.Limb.Length > 0 && where.HasValue && !LimbMatches(r.Limb, where.Value)) { return Fit.Elsewhere; }
            if (r.IfAny.Length > 0 && !Split(r.IfAny).Any(id => on.Any(a => a.Identifier == id))) { return Fit.Needless; }
            if (Split(r.Given).Any(id => r.GivenAnywhere && health != null ? Strength(health, id) > 0f : on.Any(a => a.Identifier == id))) { return Fit.Given; }
            if (ForbiddenThere(r, on)) { return Fit.Forbidden; }
            return Split(r.Requires).All(id => on.Any(a => a.Identifier == id)) ? Fit.Open : Fit.Step;
        }

        /// <summary>
        /// The entry's best standing: on the limb given (with <paramref name="on"/>, what is there), or with no limb (what
        /// to fetch, or an affliction on no limb) on any limb that has what it is for, or one the entry names; otherwise on
        /// the patient as a whole.
        /// </summary>
        private static Fit Standing(Remedy r, CharacterHealth health, Limb limb, List<Affliction> on = null)
        {
            if (limb != null) { return FitAt(r, on ?? Present(health, limb).ToList(), limb.type, health); }
            var best = Fit.Elsewhere;
            bool placed = false;
            foreach (var place in Places(r, health))
            {
                placed = true;
                var fit = FitAt(r, Present(health, place).ToList(), place.type, health);
                if (fit < best) { best = fit; }
                if (best == Fit.Open) { break; }
            }
            return placed ? best : FitAt(r, on ?? Present(health, null).ToList(), null, health);
        }

        /// <summary>Where the entry stands for this affliction: on its limb, or (one on no limb) where the entry would go.</summary>
        private static Fit StandingFor(Remedy r, CharacterHealth health, Affliction a) =>
            Standing(r, health, a.Prefab.LimbSpecific ? health.GetAfflictionLimb(a) : null);

        /// <summary>
        /// Whether the entry may be used now: enough of what it is for, the right limb, what it requires there, and nothing
        /// there that shows it was given or rules it out.
        /// </summary>
        private static bool Holds(Remedy r, CharacterHealth health, List<Affliction> on, Limb limb) =>
            Enough(r, health) && Standing(r, health, limb, on) == Fit.Open;

        /// <summary>
        /// Not for a little of it (a whole blood pack for 10 blood loss), unless something urgent is there; nor for more of
        /// it than the entry is good for (upto: antibiotics on an abdominal infection above 20). A renewal counts from a little
        /// lower while its hold is in (<see cref="FromOn"/>, review round 6).
        /// </summary>
        private static bool Enough(Remedy r, CharacterHealth health) =>
            !TooLate(r, health) && (r.From <= 0f || Strength(health, r.For) >= FromOn(r, health) || Split(r.OrWith).Any(id => Strength(health, id) > 0f));

        private static float Strength(CharacterHealth health, Identifier id) =>
            health.GetAllAfflictions().Where(a => a.Identifier == id).Select(a => a.Strength).DefaultIfEmpty(0f).Max();

        /// <summary>
        /// A strict entry (Neurotrauma's cast is used up whether its check succeeds or not, a wrench that fails breaks the
        /// limb: its checks are a chance of skill/required) only for someone with the whole skill it checks, or with
        /// <see cref="Remedy.EasedSkill"/> while what eases it is on the patient (<paramref name="health"/>); any other
        /// entry, or no user known, always.
        /// </summary>
        internal static bool Skilled(Remedy r, Character user, CharacterHealth health = null)
        {
            if (!MedicMay(r, user)) { return false; }
            if (!r.Strict || user == null || !SkillCheck(r, out var skill, out float level)) { return true; }
            float have = user.GetSkillLevel(skill);
            return have >= level || (Easable(r) && have >= r.EasedSkill && health != null && Eased(r, health));
        }

        /// <summary>
        /// The user passes a maker's own skill check for sure (an item's RequiredSkill, read by the scan, or &lt;Produce
        /// skill&gt;): vanilla's ApplyTreatment rolls Rand(0, 0.5) against (skill − required + 100) / 200, so below the
        /// requirement it can fail, and a failed opiate overdoses more (Neurotrauma's fentanyl: 40 instead of 25). No user
        /// known, or no check: yes.
        /// </summary>
        internal static bool Sure(Remedy maker, Character user) =>
            user == null || !SkillCheck(maker, out var skill, out float level) || user.GetSkillLevel(skill) >= level;

        /// <summary>A painkiller (or what else <see cref="Remedy.Eased"/> lists) counts from this strength on (Neurotrauma: above 0.5).</summary>
        private const float EasedFrom = 1f;

        private static bool Easable(Remedy r) => r.Eased.Length > 0 && r.EasedSkill > 0f;

        /// <summary>What eases the entry's skill check is on the patient now.</summary>
        private static bool Eased(Remedy r, CharacterHealth health) => Split(r.Eased).Any(id => Strength(health, id) >= EasedFrom);

        /// <summary>"medical:40" → medical, 40 (false: none, or not readable).</summary>
        private static bool SkillCheck(Remedy r, out Identifier skill, out float level)
        {
            skill = Identifier.Empty;
            level = 0f;
            int cut = r.Skill.IndexOf(':');
            if (cut <= 0 || !float.TryParse(r.Skill.Substring(cut + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out level)) { return false; }
            skill = r.Skill.Substring(0, cut).Trim().ToIdentifier();
            return true;
        }

        /// <summary>
        /// The user could use a strict entry once what eases it is there (no user known, or not strict: yes). A step
        /// towards an entry this user can never use (a cast for a medic below 40) would only waste the first item.
        /// </summary>
        internal static bool CouldUse(Remedy r, Character user)
        {
            if (!MedicMay(r, user)) { return false; }
            if (!r.Strict || user == null || !SkillCheck(r, out var skill, out float level)) { return true; }
            return user.GetSkillLevel(skill) >= (Easable(r) ? Math.Min(level, r.EasedSkill) : level);
        }

        /// <summary>
        /// The user could use the strict entry only with what eases it, and none of that is on the patient yet: the step
        /// first is to give what makes it (a painkiller before the wrench).
        /// </summary>
        private static bool NeedsEasing(Remedy r, Character user, CharacterHealth health) =>
            Easable(r) && user != null && !Skilled(r, user, health) && CouldUse(r, user);

        /// <summary>
        /// Where an entry would go on a patient when no limb is given, one limb per limb health: each limb with what it is
        /// for (when that is on a limb), else each limb the entry names; none: the patient as a whole.
        /// </summary>
        private static IEnumerable<Limb> Places(Remedy r, CharacterHealth health)
        {
            var seen = new HashSet<int>();
            if (AfflictionPrefab.Prefabs.TryGet(r.For, out var prefab) && prefab.LimbSpecific)
            {
                foreach (var a in health.GetAllAfflictions())
                {
                    if (a.Identifier != r.For || a.Strength <= 0f || health.GetAfflictionLimb(a) is not Limb at || !seen.Add(at.HealthIndex)) { continue; }
                    yield return at;
                }
                yield break;
            }
            if (r.Limb.Length == 0 || health.Character?.AnimController?.Limbs is not Limb[] limbs) { yield break; }
            foreach (var l in limbs)
            {
                if (l == null || l.IsSevered || !LimbMatches(r.Limb, l.type) || !seen.Add(l.HealthIndex)) { continue; }
                yield return l;
            }
        }

        /// <summary>
        /// Why not (null: fine): CWP's entries for this item on what is there all fail their conditions (or are strict and
        /// the user lacks the skill), and the item declares nothing of its own for any of it.
        /// </summary>
        private static string Blocked(Identifier item, CharacterHealth health, List<Affliction> on, Limb limb, Character user)
        {
            bool any = false;
            foreach (var a in on)
            {
                if (Of(a.Identifier) is not Condition c) { continue; }
                bool own = false;
                foreach (var r in c.Remedies)
                {
                    if (r.Item != item || r.Source == Source.Declared || r.Effect <= 0f) { continue; }
                    own = true;
                    if (Holds(r, health, on, limb) && Skilled(r, user, health)) { return null; }
                    any = true;
                }
                if (!own && Declares(c, item, a, health)) { return null; }
                // Its own claim where CWP's entries say nothing is needed there (a hammer for a dirty bandage without a wound).
                if (!own && c.Remedies.Any(r => r.Item == item && r.Source == Source.Declared && r.Effect > 0f) && NeedlessHere(c.Remedies, health, a)) { any = true; }
            }
            return any ? "條件不符" : null;
        }

        /// <summary>
        /// The item itself says it treats this (its SuitableTreatment), and vanilla would treat it now (at its threshold,
        /// not kept from bots): that stands, whatever CWP's entries for other afflictions say. CWP's own entry for the same
        /// item and affliction replaces the declaration (with its conditions), so this is only asked without one.
        /// </summary>
        private static bool Declares(Condition c, Identifier item, Affliction a, CharacterHealth health) =>
            a.Prefab.TreatmentThreshold <= a.Prefab.MaxStrength && a.Strength + health.GetTotalAdjustedAfflictionStrength(a, 0.3f, includeSameAffliction: false) >= a.Prefab.TreatmentThreshold &&
            c.Remedies.Any(r => r.Item == item && r.Source == Source.Declared && r.Effect > 0f) && !NeedlessHere(c.Remedies, health, a);

        /// <summary>
        /// CWP's entries say the affliction needs nothing where it is: each of them with &lt;ifany&gt; finds none of what
        /// it is for there (a dirty bandage without a wound under it). Then an item's own claim on it (another mod's knife
        /// or hammer that takes bandages off) doesn't make it worth a trip or a use either.
        /// </summary>
        private static bool NeedlessHere(IEnumerable<Remedy> remedies, CharacterHealth health, Affliction a)
        {
            bool needless = false;
            foreach (var r in remedies)
            {
                if (r.Source == Source.Declared || r.Effect <= 0f || r.IfAny.Length == 0) { continue; }
                if (StandingFor(r, health, a) != Fit.Needless) { return false; }
                needless = true;
            }
            return needless;
        }

        /// <summary>
        /// The entries that help with it, without the declarations CWP's own entry for the same item replaces (Neurotrauma's
        /// blood packs declare 100 against any blood loss, CWP's count from 40), as <see cref="NeedsCare(Affliction, CharacterHealth)"/> reads them.
        /// Nor what was learnt this round not to help with it (Efficacy): the reports never ask for it.
        /// </summary>
        private static List<Remedy> Helping(Condition c) =>
            c.Remedies.Where(r => r.Effect > 0f && !NoUse(r.Item, c.Prefab.Identifier, null, null) &&
                !(r.Source == Source.Declared && c.Remedies.Any(o => o.Source != Source.Declared && o.Item == r.Item))).ToList();

        /// <summary>For the reports: the entries for one affliction, sorted by how they stand where it is.</summary>
        private sealed class Choices
        {
            /// <summary>Usable now or after another step (<see cref="Steps"/>).</summary>
            public readonly List<Remedy> Open = new List<Remedy>(), Steps = new List<Remedy>();
            /// <summary>The first given already and still working (a drug's marker, a cast).</summary>
            public Remedy Waiting;
            /// <summary>The first not allowed with what is there (streptokinase and a stroke).</summary>
            public Remedy Forbidden;
            /// <summary>Every entry only counts from more of it on (blood loss below 30): nothing to do yet.</summary>
            public bool Early;
            /// <summary>Some entry isn't needed where it is (&lt;ifany&gt;: a dirty bandage on a limb without a wound).</summary>
            public bool Needless;
            /// <summary>The first entry it is too strong for now (upto: antibiotics on an infection above 20).</summary>
            public Remedy Late;
            /// <summary>Nothing to do about it there at all: not a problem worth naming.</summary>
            public bool NotNeeded => Needless && Open.Count == 0 && Waiting == null && Forbidden == null;
        }

        /// <summary>
        /// For the reports: of the entries that help, how each stands where the affliction is (its limb, not the whole
        /// patient: a cast on the right arm says nothing about the left leg).
        /// </summary>
        private static Choices Options(List<Remedy> helping, CharacterHealth health, Affliction a)
        {
            var o = new Choices();
            bool enough = false, needless = NeedlessHere(helping, health, a);
            foreach (var r in helping)
            {
                if (TooLate(r, health)) { o.Late ??= r; continue; }
                if (!Enough(r, health)) { continue; }
                enough = true;
                var fit = r.Source == Source.Declared ? (needless ? Fit.Needless : Fit.Open) : StandingFor(r, health, a);
                switch (fit)
                {
                    case Fit.Open: o.Open.Add(r); break;
                    case Fit.Step: o.Open.Add(r); o.Steps.Add(r); break;
                    case Fit.Given: o.Waiting ??= r; break;
                    case Fit.Needless: o.Needless = true; break;
                    case Fit.Forbidden: o.Forbidden ??= r; break;
                }
            }
            o.Early = helping.Count > 0 && !enough && o.Late == null;
            return o;
        }

        /// <summary>
        /// Every affliction an entry or a maker looks for (requires, forbids, given, ifany, orwith, eased, &lt;Hold&gt;): what
        /// the test harness shows.
        /// </summary>
        internal static HashSet<Identifier> ConditionAfflictions()
        {
            Build();
            var ids = new HashSet<Identifier>(holds.Select(h => h.Affliction).Concat(BedIds()));
            foreach (var r in conditions.Values.SelectMany(c => c.Remedies).Concat(producers.Values.SelectMany(p => p)))
            {
                ids.UnionWith(Split(r.Requires));
                ids.UnionWith(ForbidIds(r.Forbids));
                ids.UnionWith(Split(r.Given));
                ids.UnionWith(Split(r.IfAny));
                ids.UnionWith(Split(r.OrWith));
                ids.UnionWith(Split(r.Eased));
            }
            return ids;
        }

        private static IEnumerable<Identifier> Split(string ids) =>
            ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => s.ToIdentifier());
    }
}
