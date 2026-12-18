using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 處置步驟 (treatment steps). Neurotrauma's treatments are trees: a cast needs the limb bandaged first, and a medic
    /// below 60 has to get a painkiller working before reducing a dislocation. Vanilla only gives an item where it treats
    /// something, so the first step never happened: a broken leg went untreated for a whole round. Here, when an
    /// affliction has a known remedy that still needs a state where the affliction is (requires="bandaged", or what eases
    /// a strict check for this user), the items that make that state become suitable there, with the remedy's own value
    /// for that affliction (its effect times the strength), unless &lt;Avoid&gt;ed there. A maker that needs a state
    /// itself goes one level deeper (at most <see cref="MaxDepth"/>, never in a circle, never into surgery). What makes a
    /// state: the items' own effects when applied (scanned in MedicalKnowledge.Producers.cs) and medical.xml's
    /// &lt;Produce&gt; for what a mod's code adds. Only towards a remedy this user could then use and can get (carried, or
    /// aboard where the rescue gate lets it take one, and not kept from a passenger for the crew: else a bandage was used
    /// up for a cast that would never come), and never twice: the step is gone once its state is there or the remedy
    /// shows it was given (a cast). Of the makers, only those this user passes the item's own check with for sure (a
    /// failed opiate overdoses), none an overdose rules out, and the gentlest first. Asked for every affliction of every
    /// patient a rescuer looks at, every half second: nothing to do for a patient without an affliction that has a step,
    /// else kept per patient, limb and user for a second, or until the patient's afflictions change.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>Give <see cref="Item"/> (it makes <see cref="State"/>) so that <see cref="Then"/> can treat <see cref="For"/>.</summary>
        internal sealed class Step
        {
            public Identifier Item, State;
            public Remedy Then;
            public Affliction For;
            /// <summary>Where it goes (null: on no limb; a bot's treatment on no limb goes to the torso with Neurotrauma).</summary>
            public Limb Limb;
            /// <summary>What vanilla's question would give <see cref="Then"/> for <see cref="For"/>.</summary>
            public float Value;
            public int Depth;
        }

        /// <summary>How deep a chain goes: what makes what makes what the remedy needs.</summary>
        private const int MaxDepth = 3;
        private const double StepCacheTime = 1.0, StepNoteEvery = 120.0;
        private static readonly List<Step> NoSteps = new List<Step>();

        private static readonly Dictionary<(CharacterHealth, int, Character), (double At, int Signature, List<Step> Steps)> stepCache =
            new Dictionary<(CharacterHealth, int, Character), (double, int, List<Step>)>();
        /// <summary>Each patient's <see cref="Signature"/>, worked out once a frame.</summary>
        private static readonly Dictionary<CharacterHealth, (double At, int Value)> signed = new Dictionary<CharacterHealth, (double, int)>();
        private static readonly Dictionary<(Character, Identifier, Identifier), double> stepNoted = new Dictionary<(Character, Identifier, Identifier), double>();
        /// <summary>Patient and item pairs this round that were given as a step.</summary>
        private static readonly HashSet<(Character, Identifier)> stepped = new HashSet<(Character, Identifier)>();

        private static void ResetSteps()
        {
            stepCache.Clear();
            signed.Clear();
            stepNoted.Clear();
            stepped.Clear();
            makerItems.Clear();
            stepAfflictions.Clear();
        }

        /// <summary>Ask again for this patient (the test harness changes afflictions, skills and items within the frame).</summary>
        private static void ForgetSteps(Character c)
        {
            var health = c?.CharacterHealth;
            if (health == null) { return; }
            foreach (var key in stepCache.Keys.Where(k => k.Item1 == health).ToList()) { stepCache.Remove(key); }
            signed.Remove(health);
            RescueGate.ForgetAboard();
        }

        /// <summary>
        /// The steps to do first on this patient there (no limb: on the whole patient, each affliction where it is) for this
        /// user. Asked about a limb, only the afflictions on that limb: one on no limb is treated with no limb by vanilla.
        /// </summary>
        internal static List<Step> StepsAt(CharacterHealth health, Limb limb, Character user)
        {
            if (!Settings.Steps || health?.Character == null) { return NoSteps; }
            Build();
            // Without a mod that has steps (vanilla) nothing makes a state anything needs: no cost at all. A patient with
            // nothing an entry needs a step for (most of them) costs one look at their afflictions.
            if (producers.Count == 0 || !health.GetAllAfflictions().Any(a => a.Strength > 0f && stepAfflictions.Contains(a.Identifier))) { return NoSteps; }
            double now = Timing.TotalTime;
            var key = (health, limb?.HealthIndex ?? -1, user);
            int signature = Signature(health, now);
            if (stepCache.TryGetValue(key, out var known) && known.Signature == signature && now >= known.At && now - known.At < StepCacheTime) { return known.Steps; }
            if (stepCache.Count > 512) { stepCache.Clear(); }
            var steps = FindSteps(health, limb, user);
            stepCache[key] = (now, signature, steps);
            return steps;
        }

        /// <summary>
        /// What is on the patient where (a bandage put on, a painkiller starting to work changes it). Worked out once a frame:
        /// it looks up every limb affliction's limb, and vanilla asks for every affliction and item.
        /// </summary>
        private static int Signature(CharacterHealth health, double now)
        {
            if (signed.TryGetValue(health, out var known) && known.At == now) { return known.Value; }
            int sum = 0, n = 0;
            foreach (var a in health.GetAllAfflictions())
            {
                if (a.Strength <= 0f) { continue; }
                n++;
                int at = a.Prefab.LimbSpecific ? health.GetAfflictionLimb(a)?.HealthIndex ?? -1 : -1;
                sum += (a.Identifier.GetHashCode() * 31 + at) * (a.Strength >= EasedFrom ? 3 : 1);
            }
            int value = sum * 397 + n;
            if (signed.Count > 256) { signed.Clear(); }
            signed[health] = (now, value);
            return value;
        }

        private static List<Step> FindSteps(CharacterHealth health, Limb limb, Character user)
        {
            var steps = new List<Step>();
            var at = new Dictionary<int, List<Affliction>>();
            List<Affliction> On(Limb place)
            {
                int index = place?.HealthIndex ?? -1;
                if (!at.TryGetValue(index, out var list)) { at[index] = list = Present(health, place).ToList(); }
                return list;
            }
            foreach (var a in health.GetAllAfflictions().ToList())
            {
                // Worth a step from where vanilla would treat it (one kept from vanilla bots: from 10).
                if (a.Prefab.IsBuff || a.Strength < Math.Min(a.Prefab.TreatmentThreshold, 10f) || Of(a.Identifier) is not Condition c || c.Symptom) { continue; }
                var own = a.Prefab.LimbSpecific ? health.GetAfflictionLimb(a) : null;
                if (limb != null && (own == null || own.HealthIndex != limb.HealthIndex)) { continue; }
                foreach (var r in c.Remedies)
                {
                    if (r.Source == Source.Declared || r.Effect <= 0f || IsSurgical(r) || !Enough(r, health) || !CouldUse(r, user)) { continue; }
                    foreach (var place in StepPlaces(r, health, own))
                    {
                        var on = On(place);
                        var fit = FitAt(r, on, place?.type, health);
                        bool all = fit == Fit.Step;
                        if (!all && !(fit == Fit.Open && NeedsEasing(r, user, health))) { continue; }
                        // The remedy itself has to be possible afterwards there, with one this user can get and may use on
                        // this patient (a passenger's last casts stay for the crew: no bandage for them either).
                        if (Avoided(r.Item, place?.type) != null || !Stocked(r.Item, user, health.Character) || Passengers.Keeps(health.Character, user, r.Item)) { continue; }
                        var states = all ? Split(r.Requires).Where(id => !on.Any(x => x.Identifier == id)).ToList() : Split(r.Eased).ToList();
                        Prepare(steps, states, all, health, user, place, on, r, a, DependentValue(r, a), 1, new HashSet<Identifier>());
                    }
                }
            }
            return steps;
        }

        /// <summary>Where the remedy would go: the affliction's limb, or (one on no limb) where the entry names, else no limb.</summary>
        private static IEnumerable<Limb> StepPlaces(Remedy r, CharacterHealth health, Limb own)
        {
            if (own != null) { return new[] { own }; }
            var places = Places(r, health).ToList();
            return places.Count > 0 ? places : new Limb[] { null };
        }

        /// <summary>
        /// Steps that make <paramref name="states"/> there: each of them (<paramref name="all"/>: requires; a missing one that
        /// nothing can make means none of the others is worth doing), or one of them (what eases a check). Into
        /// <paramref name="steps"/> only when that works out.
        /// </summary>
        private static bool Prepare(List<Step> steps, List<Identifier> states, bool all, CharacterHealth health, Character user, Limb place,
            List<Affliction> on, Remedy then, Affliction a, float value, int depth, HashSet<Identifier> path)
        {
            if (states.Count == 0) { return false; }
            var found = new List<Step>();
            bool any = false;
            foreach (var state in states)
            {
                bool made = Make(found, state, health, user, place, on, then, a, value, depth, path);
                if (all && !made) { return false; }
                any |= made;
            }
            if (!any) { return false; }
            steps.AddRange(found);
            return true;
        }

        /// <summary>
        /// The makers of one state usable there, or (a level deeper) what they need first. Each is worth the value of what
        /// it opens, the gentlest a little more (<see cref="Gentle"/>: vanilla gives and fetches it first).
        /// </summary>
        private static bool Make(List<Step> steps, Identifier state, CharacterHealth health, Character user, Limb place,
            List<Affliction> on, Remedy then, Affliction a, float value, int depth, HashSet<Identifier> path)
        {
            if (depth > MaxDepth || SurgicalStates.Contains(state.Value) || !producers.TryGetValue(state, out var makers) || !path.Add(state)) { return false; }
            bool made = false;
            try
            {
                foreach (var p in makers)
                {
                    if (!MakerAllowed(p, user, health, place)) { continue; }
                    // 2.22.8 castbandage (8M-7): a plain bandage first when one can be had (MedicalKnowledge.DoseAudit.cs).
                    if (PlainerAt(p, state, makers, user, health, place)) { continue; }
                    var fit = FitAt(p, on, place?.type, health);
                    if (fit == Fit.Open && MakerSure(p, user, health))
                    {
                        steps.Add(new Step { Item = p.Item, State = state, Then = then, For = a, Limb = place, Value = value * Gentle(p.Item), Depth = depth });
                        made = true;
                    }
                    else if (fit == Fit.Step)
                    {
                        var first = Split(p.Requires).Where(id => !on.Any(x => x.Identifier == id)).ToList();
                        made |= Prepare(steps, first, true, health, user, place, on, then, a, value, depth + 1, path);
                    }
                    else if (fit == Fit.Open && NeedsEasing(p, user, health))
                    {
                        made |= Prepare(steps, Split(p.Eased).ToList(), false, health, user, place, on, then, a, value, depth + 1, path);
                    }
                }
            }
            finally { path.Remove(state); }
            return made;
        }

        /// <summary>
        /// What vanilla's question would give the remedy for this affliction once it can be used: its effect times the
        /// strength (vanilla's scale, lowered as vanilla lowers a strong item against a light affliction), or, for one kept
        /// from vanilla bots, what <see cref="Adjust"/> adds for it.
        /// </summary>
        private static float DependentValue(Remedy r, Affliction a)
        {
            float strength = Math.Max(a.Strength, 1f);
            if (a.Prefab.TreatmentThreshold > a.Prefab.MaxStrength) { return r.Effect * strength / 100f; }
            float value = r.Effect * strength;
            return r.Effect > strength ? value / MathHelper.Clamp(r.Effect / strength, 1f, 10f) : value;
        }

        /// <summary>
        /// Where the user can get one: carried, aboard where the rescue gate lets it take one (<see cref="RescueGate.Reachable"/>:
        /// on our sub, not in a crewmate's hands, not locked away, not cargo or goods), or on the patient when the patient
        /// is down (vanilla takes from them then). A cast it can't take made the bandage before it a waste, and a wrench it
        /// can't take made the painkiller one, again each time it wore off. No user known: one is aboard. Never a banned one.
        /// </summary>
        private static bool Stocked(Identifier item, Character user, Character patient = null)
        {
            bool Carries(Character c) => c?.Inventory?.FindItem(i => i.Prefab.Identifier == item && i.Condition > 0f, recursive: true) != null;
            return !ItemBans.Banned(item) && ((user != null ? RescueGate.Reachable(item, user, patient) : CountAboard(item) > 0) || (patient != null && patient.IsIncapacitated && Carries(patient)));
        }

        /// <summary>
        /// From <see cref="Adjust"/>: each step there becomes suitable with the value of what it opens (added to what vanilla
        /// already counts for the item, so its own "makes it worse" stays). Said once in a while per patient and step.
        /// </summary>
        private static void AddSteps(CharacterHealth health, Dictionary<Identifier, float> suitability, Limb limb, Character user)
        {
            var steps = StepsAt(health, limb, user);
            if (steps.Count == 0) { return; }
            var done = new HashSet<(Identifier, Affliction)>();
            foreach (var s in steps)
            {
                // Not for what is being watched (Watch): no bandage for a small cut that heals by itself. Nor while the
                // patient is in arrest (2.20.7): the life-savers come first, the bandage for a cast waits.
                if (Watch.Watched(health.Character, s.For, user) || Resuscitation.PausesSteps(health.Character, s.For.Identifier, user) || !done.Add((s.Item, s.For))) { continue; }
                suitability[s.Item] = suitability.GetValueOrDefault(s.Item) + s.Value;
                stepped.Add((health.Character, s.Item));
                NoteStep(health.Character, s);
            }
        }

        private static void NoteStep(Character patient, Step s)
        {
            double now = Timing.TotalTime;
            var key = (patient, s.For.Identifier, s.Item);
            if (stepNoted.TryGetValue(key, out double last) && now - last < StepNoteEvery) { return; }
            if (stepNoted.Count > 256) { stepNoted.Clear(); }
            stepNoted[key] = now;
            Log.Line($"[CWP 醫療] {patient.Name} 的 {s.For.Prefab.Name.Value}{(s.Limb != null ? $"（{MainLimb(s.Limb.type)}）" : "")}：{ItemName(s.Then.Item)} 要先有 {Name(s.State)}" +
                $" → 下一步先用 {ItemName(s.Item)}{(s.Depth > 1 ? $"（第 {s.Depth} 層）" : "")}", Color.LightBlue);
        }

        /// <summary>
        /// For <see cref="SuitabilityPostfix"/>: how well the item treats this affliction as a step there (the effect of the
        /// remedy it opens), so vanilla's rescuer applies it to that affliction's limb; 0 when it isn't one.
        /// </summary>
        internal static float StepEffect(AfflictionPrefab prefab, Identifier item, CharacterHealth health, Limb limb, Character user)
        {
            float best = 0f;
            foreach (var s in StepsAt(health, limb, user))
            {
                if (s.Item == item && s.For.Prefab == prefab && s.Then.Effect > best) { best = s.Then.Effect; }
            }
            return best;
        }

        /// <summary>The item is a step towards treating this affliction (where it is) for this medic.</summary>
        private static bool IsStep(Identifier item, Affliction a, CharacterHealth health, Character medic) =>
            StepsAt(health, a.Prefab.LimbSpecific ? health.GetAfflictionLimb(a) : null, medic).Any(s => s.Item == item && s.For == a);

        /// <summary>The remedy a step with this item opens for the affliction (for the reports), or null.</summary>
        private static Remedy StepThen(Identifier item, Affliction a, CharacterHealth health, Character medic) =>
            StepsAt(health, a.Prefab.LimbSpecific ? health.GetAfflictionLimb(a) : null, medic).FirstOrDefault(s => s.Item == item && s.For == a)?.Then;
    }
}
