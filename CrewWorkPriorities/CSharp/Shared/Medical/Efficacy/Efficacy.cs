using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 無效治療 (2.20.5). The user plays with many mods whose medical items declare by vanilla XML what they treat, while
    /// Neurotrauma replaces the medical model: such an item can be declared for a type Neurotrauma uses otherwise, lower
    /// an affliction Neurotrauma works out again from its own state at its next update, or need something only
    /// Neurotrauma knows. Nobody can audit them all, so the crew learns from the result. Every item a managed bot applies
    /// for a patient's affliction (the rescue, its own first aid, self-aid: all go through Item.ApplyTreatment) is noted
    /// with the strength before, its natural trend before (Watch's history) and the states it is known to make. After a
    /// settle time (<see cref="SettleFor"/>) it is judged (<see cref="Judge"/>): it helped, it did nothing beyond the
    /// natural course, or nothing can be said (two items for the same affliction meanwhile, a new hit, a skill check it
    /// may have failed). An item that did nothing twice, at two different times, and never helped is given up on for
    /// that affliction for the round: MedicalKnowledge offers it no more for it (Adjust, "沒有效果") and the reports
    /// don't ask for it. Other mods' items are also known in advance (Efficacy.Origin.cs) and rank below proven ones.
    /// </summary>
    internal static partial class Efficacy
    {
        internal static Module Register() => new Module("無效治療")
        {
            // 2.22.8 (8M-1, 8M-2): the dose log's watch and round reset ride on this module (DoseLog.cs).
            Tick = (m, c) =>
            {
                Update();
                DoseLog.Tick();
            },
            Reset = () =>
            {
                Reset();
                DoseLog.Reset();
            },
            // Before Neurotrauma's own prefix (Normal), which runs the item's code: the strengths read here are from before
            // it. Before NeurotraumaCare's too, which moves a treatment with no limb to the torso: the limb as vanilla gave it
            // tells which affliction it was for. 2.22.6 K2 (SPEC-2.22.6 §3.9): TreatmentPrefix is called first from the merged
            // Item.ApplyTreatment patch at VeryHigh (Medical/Patches/TreatPatches).
        };

        /// <summary>The natural trend before a treatment is the change over this many seconds (several Neurotrauma updates).</summary>
        private const double RateSpan = 10.0;
        /// <summary>A state counts as made when it rose at least this much.</summary>
        private const float MarkerRise = 0.5f;

        /// <summary>One application waiting for its verdict.</summary>
        private sealed class Dose
        {
            public Character Patient, User;
            public Identifier Item, Affliction;
            /// <summary>The limb health it went to (-1: the affliction is on no limb).</summary>
            public int Index;
            public double At, Until;
            public float Before, Rate, Last;
            /// <summary>The highest strength right before a merged repeat (NaN: none): what Neurotrauma put back meanwhile.</summary>
            public float Repeated = float.NaN;
            public bool ByFall, ByMarker, Seen, Mixed, Hit, Chancy;
            public int Doses = 1;
            /// <summary>States looked at: their strength before, where (limb health or -1).</summary>
            public readonly List<(Identifier Id, int Index, float Before)> Markers = new List<(Identifier, int, float)>();
        }

        /// <summary>What was learnt about one item against one affliction this round.</summary>
        private sealed class Pair
        {
            public int Failures;
            public double LastFailure = double.NegativeInfinity;
            public bool Worked, Useless;
        }

        /// <summary>Dev harness only: nothing is learnt (the scenarios set afflictions by hand).</summary>
        internal static ref bool TestOff => ref Mine.TestOff;

        private static List<Dose> doses => Mine.doses;
        private static Dictionary<(Identifier Item, Identifier Affliction), Pair> pairs => Mine.pairs;
        private static HashSet<(Identifier Item, Identifier Affliction)> useless => Mine.useless;
        /// <summary>Per patient, affliction and limb health: the last application, and the natural course it was judged against.</summary>
        private static Dictionary<(Character, Identifier, int), (double At, float Rate)> lastGiven => Mine.lastGiven;
        private static readonly Dictionary<Identifier, float> durations = new Dictionary<Identifier, float>();
        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref int worked => ref Mine.worked;
        private static ref int failed => ref Mine.failed;
        private static ref int unknown => ref Mine.unknown;

        /// <summary>Learning is on (the setting, the medical knowledge in use, where bots are simulated).</summary>
        internal static bool On => MedicalKnowledge.Settings.Learn && !TestOff && MedicalKnowledge.Settings.Use && Config.Enabled && Config.IsAuthority;

        /// <summary>Some pair was given up on this round (the filters cost nothing until then).</summary>
        internal static bool AnyUseless => useless.Count > 0;

        /// <summary>This item was learnt not to help with this affliction this round.</summary>
        internal static bool Useless(Identifier item, Identifier affliction) => useless.Count > 0 && useless.Contains((item, affliction));

        public static void Reset()
        {
            doses.Clear();
            pairs.Clear();
            useless.Clear();
            lastGiven.Clear();
            durations.Clear();
            nextUpdate = 0.0;
            worked = failed = unknown = 0;
            TestOff = false;
            ResetOrigins();
            ResetFeeders();
        }

        /// <summary>
        /// Prefix of Item.ApplyTreatment: a managed bot treating a patient it is rescuing, or itself. Notes the affliction
        /// it is for (MedicalKnowledge.IntendedFor) as it stands before the item acts.
        /// </summary>
        public static void TreatmentPrefix(Item __instance, Character user, Character character, Limb targetLimb)
        {
            try
            {
                // 2.21.0: a player's treatment is noted for the roster (a player treating a patient holds the board's Treat).
                PlayerWatch.NoteTreatment(user, character);
                if (!On || __instance == null || user == null || character?.CharacterHealth == null || character.IsDead || !Config.IsManagedBot(user)) { return; }
                if (user != character && !Rescuing(user, character)) { return; }
                Given(user, character, __instance, targetLimb);
            }
            catch (Exception e) { ModLog.Error("Efficacy.Treatment", e); }
        }

        /// <summary>The bot is giving first aid to this patient (not operating, not a blood draw).</summary>
        private static bool Rescuing(Character user, Character patient) =>
            user.AIController is HumanAIController ai &&
            ai.ObjectiveManager.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Any(o => o is AIObjectiveRescue r && r.Target == patient) == true;

        private static void Given(Character user, Character patient, Item item, Limb limb)
        {
            var health = patient.CharacterHealth;
            var id = item.Prefab.Identifier;
            var a = MedicalKnowledge.IntendedFor(health, id, limb, user);
            if (a == null) { return; }
            Record(user, patient, id, a, limb);
            double now = GameClock.Now;
            int index = a.Prefab.LimbSpecific ? health.GetAfflictionLimb(a)?.HealthIndex ?? limb?.HealthIndex ?? -1 : -1;
            var key = (patient, a.Identifier, index);
            // Given again soon after: the history right before holds that treatment's own drop, not the course, so the
            // course measured before the series stands (none once something in it worked: the course changed then).
            float rate = lastGiven.TryGetValue(key, out var last) && now - last.At < RateSpan ? last.Rate : Watch.TrendOf(a, RateSpan);
            lastGiven[key] = (now, rate);
            // The same item again for it while the first waits (vanilla gives again every 2 s): one verdict for all of them.
            // The strength right before it (this prefix runs before the item acts) is kept: an item whose drop Neurotrauma
            // works out again at its next update shows here as the old level, whatever the verdict's own sample catches.
            if (doses.FirstOrDefault(d => d.Patient == patient && d.Item == id && d.Affliction == a.Identifier && d.Index == index) is Dose same)
            {
                same.Doses++;
                same.Repeated = WithRepeats(a.Strength, same.Repeated);
                return;
            }
            var claim = MedicalKnowledge.ClaimOf(id, a, health, limb, user);
            var dose = new Dose
            {
                Patient = patient, User = user, Item = id, Affliction = a.Identifier, Index = index, At = now,
                Until = now + SettleFor(MedicalKnowledge.Settings.Settle, Duration(item)),
                Before = a.Strength, Last = a.Strength, ByFall = claim.ByFall, Rate = rate,
                // A reusable device (an AED, a bag valve mask) costs nothing to try again, and some only work by chance
                // (an AED on a cardiac arrest): it is never given up on.
                Chancy = claim.SkillShort || Chancy(item, user) || MedicalKnowledge.IsDevice(id),
            };
            int at = limb?.HealthIndex ?? -1;
            foreach (var marker in claim.Markers)
            {
                if (!AfflictionPrefab.Prefabs.TryGet(marker, out var state)) { continue; }
                int where = state.LimbSpecific ? at : -1;
                float level = Level(health, marker, where);
                dose.Markers.Add((marker, where, level));
                // Already at its most: it can't rise, so it can't show anything.
                if (level < state.MaxStrength - MarkerRise) { dose.ByMarker = true; }
            }
            foreach (var surgical in MedicalKnowledge.SurgeryStates)
            {
                var sid = surgical.ToIdentifier();
                if (dose.Markers.Any(m => m.Id == sid)) { continue; }
                dose.Markers.Add((sid, at, Level(health, sid, at)));
            }
            // Two different items for the same affliction within the settle time: neither is judged.
            foreach (var other in doses)
            {
                if (other.Patient != patient || other.Item == id || !Overlaps(other.At, other.Until, now)) { continue; }
                if (other.Affliction == a.Identifier || MedicalKnowledge.TreatsId(id, other.Affliction)) { other.Mixed = true; }
                if (other.Affliction == a.Identifier || MedicalKnowledge.TreatsId(other.Item, a.Identifier)) { dose.Mixed = true; }
            }
            doses.Add(dose);
        }

        /// <summary>How long the item acts: its longest status effect on use, success, failure or treatment (per prefab).</summary>
        private static float Duration(Item item)
        {
            var id = item.Prefab.Identifier;
            if (durations.TryGetValue(id, out float known)) { return known; }
            float longest = 0f;
            foreach (var component in item.Components)
            {
                if (component.statusEffectLists == null) { continue; }
                foreach (var (type, effects) in component.statusEffectLists)
                {
                    if (type is not (ActionType.OnUse or ActionType.OnSuccess or ActionType.OnFailure or ActionType.OnTreatment)) { continue; }
                    foreach (var effect in effects) { longest = Math.Max(longest, effect.Duration); }
                }
            }
            durations[id] = longest;
            return longest;
        }

        /// <summary>
        /// The user may fail the item's own skill check (vanilla rolls below its RequiredSkill; Neurotrauma's code rolls
        /// skill / the level of the item's SkillRequirementHint): a failure then says nothing about the item.
        /// </summary>
        private static bool Chancy(Item item, Character user)
        {
            if (item.Components.Any(c => c.RequiredSkills.Count > 0 && c.DegreeOfSuccess(user) < 0.5f)) { return true; }
            var hints = item.Prefab.SkillRequirementHints;
            return !hints.IsDefaultOrEmpty && hints.Any(h => user.GetSkillLevel(h.Skill) < h.Level);
        }

        /// <summary>The strongest of this affliction on the patient there (<paramref name="index"/>: a limb health; -1: anywhere).</summary>
        private static float Level(CharacterHealth health, Identifier id, int index)
        {
            float best = 0f;
            foreach (var a in health.GetAllAfflictions())
            {
                if (a.Identifier != id || a.Strength <= best) { continue; }
                if (index >= 0 && a.Prefab.LimbSpecific && health.GetAfflictionLimb(a)?.HealthIndex != index) { continue; }
                best = a.Strength;
            }
            return best;
        }

        /// <summary>From the per-bot tick: once a second, follows what waits for its verdict and judges what has settled.</summary>
        private static void Update()
        {
            AnnounceForeign();
            if (!On)
            {
                doses.Clear();
                return;
            }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextUpdate, now, 1.0)) { return; }
            for (int i = doses.Count - 1; i >= 0; i--)
            {
                var d = doses[i];
                var health = d.Patient.CharacterHealth;
                if (d.Patient.Removed || d.Patient.IsDead || health == null)
                {
                    doses.RemoveAt(i);
                    continue;
                }
                float level = Level(health, d.Affliction, d.Index);
                // A new hit meanwhile: the result says nothing about the item. Only a rise above where it stood before the
                // doses counts: Neurotrauma putting back what the item took off is the item's result, not a hit.
                if (NewHit(WithRepeats(d.Before, d.Repeated), d.Last, level) || StillFed(d, health, level)) { d.Hit = true; }
                d.Last = level;
                if (!d.Seen && d.Markers.Any(m => Level(health, m.Id, m.Index) >= m.Before + MarkerRise)) { d.Seen = true; }
                if (now < d.Until) { continue; }
                doses.RemoveAt(i);
                Settle(d, WithRepeats(level, d.Repeated), now);
            }
            if (lastGiven.Count > 512) { lastGiven.Clear(); }
        }

        /// <summary>The verdict on one application, and what it teaches about the item against the affliction.</summary>
        private static void Settle(Dose d, float after, double now)
        {
            if (!pairs.TryGetValue((d.Item, d.Affliction), out var pair)) { pairs[(d.Item, d.Affliction)] = pair = new Pair(); }
            if (pair.Useless) { return; }
            var outcome = d.Mixed || d.Hit ? Outcome.Unknown : Judge(d.Before, after, d.Rate, now - d.At, Margin(d.Before), d.Seen, d.ByFall, d.ByMarker);
            if (outcome == Outcome.Failed && d.Chancy) { outcome = Outcome.Unknown; }
            // The course changed (something helped, or a new hit): what is given again soon after isn't judged against the old one.
            var key = (d.Patient, d.Affliction, d.Index);
            if ((outcome == Outcome.Worked || d.Mixed || d.Hit) && lastGiven.TryGetValue(key, out var given)) { lastGiven[key] = (given.At, float.NaN); }
            switch (outcome)
            {
                case Outcome.Worked:
                    worked++;
                    pair.Worked = true;
                    return;
                case Outcome.Unknown:
                    unknown++;
                    return;
            }
            failed++;
            if (pair.Worked || !CountsAsNew(pair.LastFailure, d.At)) { return; }
            pair.Failures++;
            pair.LastFailure = d.At;
            string trend = float.IsNaN(d.Rate) ? "之前的趨勢不知道" : $"之前每分鐘 {d.Rate * 60f:+0.#;-0.#;0}";
            Log.Line($"[CWP 醫療] {d.User?.Name} 用 {ItemName(d.Item)} 治 {d.Patient.Name} 的 {AfflictionName(d.Affliction)}：" +
                $"{d.Before:0.#} → {after:0.#}（{now - d.At:0} 秒，{trend}{(d.Doses > 1 ? $"，給了 {d.Doses} 次" : "")}）沒有降，第 {pair.Failures} 次", Color.Orange);
            if (!Ineffective(pair.Failures, pair.Worked)) { return; }
            pair.Useless = true;
            useless.Add((d.Item, d.Affliction));
            string a = AfflictionName(d.Affliction);
            Log.Problem(LogArea.Medical, $"[CWP 醫療] {ItemName(d.Item)} 對 {a} 沒有效果（用了 {pair.Failures} 次都沒降）→ 這一局不再用它治 {a}", Color.Orange);
        }

        private static string ItemName(Identifier id) => ItemPrefab.Prefabs.TryGet(id, out var p) ? p.Name.Value : id.Value;

        private static string AfflictionName(Identifier id) => AfflictionPrefab.Prefabs.TryGet(id, out var p) ? p.Name.Value : id.Value;

        /// <summary>For cwp_status.</summary>
        public static string Summary()
        {
            if (!MedicalKnowledge.Settings.Learn) { return $"無效治療：不學（learn=\"false\"）｜{ForeignSummary()}"; }
            return $"無效治療：判斷 {worked + failed + unknown} 次（有效 {worked}、沒降 {failed}、無法判斷 {unknown}）｜這一局停用 {useless.Count} 組" +
                $"{(useless.Count > 0 ? $"（{string.Join("、", useless.Take(4).Select(p => $"{ItemName(p.Item)} 治 {AfflictionName(p.Affliction)}"))}）" : "")}｜{ForeignSummary()}";
        }
    }
}
