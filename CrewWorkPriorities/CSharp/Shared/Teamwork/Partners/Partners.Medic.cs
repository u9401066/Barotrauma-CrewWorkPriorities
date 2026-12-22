// 2.25.2: the second of a player who has a patient in his hands (held, or the health window open: PlayerWatch.HandsOn). He keeps the
// patient; the second reads what the crew's own medic would give next (the same look-up, life-savers first), or what the
// operation he does needs next (Surgery.PlayerStep), and has it brought when he doesn't carry it: one help job on the board,
// so one bot at most. Words only when they help him: the item is on its way, the life-saver is in his own bag or in the cabinet
// beside him and he hasn't used it, there is none aboard, the patient has less than a minute. CPR beside him, the medic at a
// dying patient and the cut he leaves open are 2.25.1's (FirstAidRules.Held, Resuscitation.PlayerCpr, Surgery.LeftOpen).
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A player's second at a patient (2.25.2).</summary>
    internal static partial class Partners
    {
        /// <summary>One player with one patient in his hands.</summary>
        private sealed class Case
        {
            /// <summary>The patient.</summary>
            public Character Patient;
            /// <summary>Since when, when last seen, and where he was at the last look (he drags the patient along while it moves).</summary>
            public double Since, Seen;
            public Vector2 Where;
            /// <summary>Trips for this patient so far, and the item of the last one.</summary>
            public int Trips;
            public Item Last;
            /// <summary>Items he has been told about (that he carries it, that it lies beside him, that there is none): once each.</summary>
            public readonly HashSet<Identifier> Told = new HashSet<Identifier>();
        }

        /// <summary>Hands on the patient this long (s) before the second looks: a glance at a crewmate's health is no treatment (APPROX A-25.31, with the limits below).</summary>
        private const double HandsFor = 3.0;
        /// <summary>The same case after a break up to this long (s).</summary>
        private const double CaseKept = 30.0;
        /// <summary>He carries the life-saver and hasn't used anything for this long (s): he is told.</summary>
        private const double Unused = 8.0;
        /// <summary>At most this many trips for one patient in one go: after that he has what the crew can think of.</summary>
        private const int MostTrips = 5;
        /// <summary>Remedies this close to the best one (share of its score) are as good: he has one of them, he lacks nothing.</summary>
        private const float AsGood = 0.5f;
        /// <summary>Below this vitality (vanilla's own factor, %) wounds that don't kill are worth a trip too.</summary>
        private const float WorthATrip = 75f;
        /// <summary>An item in his room this near (px) is beside him: he takes it faster himself.</summary>
        private const float Beside = 400f;
        /// <summary>The patient dies or passes out within this (s): he is warned.</summary>
        private const double TooLate = 60.0;

        private static readonly Dictionary<Character, Case> cases = new Dictionary<Character, Case>();
        private static readonly Dictionary<Identifier, float> scores = new Dictionary<Identifier, float>();

        /// <summary>Every player with a patient of ours in his hands at home.</summary>
        private static void SecondThe(double now)
        {
            foreach (var p in players)
            {
                var patient = p.SelectedCharacter;
                if (!Settings.Medic || !Treatable(p, patient)) { continue; }
                if (!cases.TryGetValue(p, out var c) || c.Patient != patient || now - c.Seen > CaseKept) { cases[p] = c = new Case { Patient = patient, Since = now, Where = p.WorldPosition }; }
                bool moving = Vector2.Distance(c.Where, p.WorldPosition) > 60f;
                (c.Seen, c.Where) = (now, p.WorldPosition);
                if (moving) { c.Since = now; }
                else if (now - c.Since >= HandsFor) { Second(p, c, now); }
            }
            if (cases.Count > 8) { foreach (var gone in cases.Where(k => now - k.Value.Seen > CaseKept).Select(k => k.Key).ToList()) { cases.Remove(gone); } }
        }

        /// <summary>A patient of ours, alive, not himself, at home with him (outside the escorts look after them).</summary>
        private static bool Treatable(Character player, Character patient) =>
            patient != null && patient != player && patient.IsHuman && !patient.IsDead && !patient.Removed && patient.CharacterHealth != null &&
            (Patients.IsCrew(patient) || Passengers.TreatedNow(patient)) && HomeScope.IsAtHome(patient) && HomeScope.IsAtHome(player);

        /// <summary>What he needs next for this patient: carried, beside him, brought, or not to be had.</summary>
        private static void Second(Character p, Case c, double now)
        {
            var patient = c.Patient;
            var ids = Needed(p, patient, out bool life);
            if (ids.Count == 0) { return; }
            if (Carried(p, ids) is Item own)
            {
                bool idle = !(PlayerWatch.LastTreated(patient, out double at) == p && now - at < Unused) && Resuscitation.PlayerCpr(patient) != p && now - c.Since >= Unused;
                if (life && idle) { Say(p, c, ids[0], patient, Lines.Get("partner.care.use", "[player]，先救命：[patient]要用[item]，你身上就有！", Values(p, patient, own.Name))); }
                return;
            }
            // The medic who treats alongside him has it: it is given in a moment.
            if (Leases.Holder(Patients.TreatKey(patient))?.Bot is Character medic && Carried(medic, ids) != null && medic.CurrentHull == patient.CurrentHull) { return; }
            var item = SupplySource.Pick(ids, SupplyAsk.Delivery(p, DrawNeed.Rescue), out _);
            if (item == null)
            {
                if (life) { Say(p, c, ids[0], patient, Lines.Get("partner.care.none", "[player]，[patient]要的[item]船上拿不到了，用別的先撐住！", Values(p, patient, ItemName(ids[0])))); }
                return;
            }
            if (item.CurrentHull != null && item.CurrentHull == p.CurrentHull && Vector2.Distance(item.WorldPosition, p.WorldPosition) <= Beside)
            {
                if (life && item.RootContainer is Item box) { Say(p, c, ids[0], patient, Lines.Get("partner.care.beside", "[player]，[patient]要用[item]，就在你旁邊的[box]裡！", Values(p, patient, item.Name).Append(("box", box.Name)).ToArray())); }
                return;
            }
            if (c.Trips >= MostTrips && item != c.Last) { return; }
            if (Teamwork.BringToPlayer(p, patient, item, life, now) && item != c.Last) { (c.Last, c.Trips) = (item, c.Trips + 1); }
        }

        /// <summary>
        /// The items that would be used next, the best first (empty: nothing worth a word): the next step of the operation he does;
        /// else what saves the life now; else, for someone badly hurt, the best remedy. Those as good as the best stay in the list.
        /// </summary>
        private static List<Identifier> Needed(Character p, Character patient, out bool life)
        {
            // The operation he does: a word only when it can't wait; else the item is brought without one.
            var step = Surgery.PlayerStep(patient, out life);
            if (!step.IsEmpty) { return Surgery.KitFor(p, step) ? new List<Identifier>() : new List<Identifier> { step }; }
            // Cut open for something the crew can't name: he knows, the crew doesn't.
            if (Surgery.SurgeryStatesOn(patient)) { return new List<Identifier>(); }
            life = true;
            scores.Clear();
            MedicalKnowledge.Lookup(patient.CharacterHealth, scores, p, null, 10f);
            var ranked = scores.Where(s => s.Value > 0f && !ItemBans.Banned(s.Key)).OrderByDescending(s => s.Value).ToList();
            var saves = new HashSet<Identifier>();
            foreach (var a in Resuscitation.LifeAfflictions(patient)) { saves.UnionWith(Resuscitation.SaversFor(a)); }
            if (patient.Bleeding > Triage.HeavyBleeding) { saves.UnionWith(Resuscitation.SaversFor(Bleeding)); }
            var first = ranked.Where(s => saves.Contains(s.Key)).ToList();
            if (first.Count == 0)
            {
                life = false;
                if (!patient.IsIncapacitated && AIObjectiveRescueAll.GetVitalityFactor(patient) >= WorthATrip) { return new List<Identifier>(); }
                first = ranked;
            }
            return first.Count == 0 ? new List<Identifier>() : first.Where(s => s.Value >= first[0].Value * AsGood).Select(s => s.Key).ToList();
        }

        private static readonly Identifier Bleeding = "bleeding".ToIdentifier();

        /// <summary>A usable one of these he carries (null: none).</summary>
        private static Item Carried(Character who, List<Identifier> ids) =>
            who?.Inventory?.FindItem(i => i.Condition > 0f && ids.Contains(i.Prefab.Identifier), recursive: true);

        /// <summary>One word about one item for this patient, once.</summary>
        private static void Say(Character p, Case c, Identifier about, Character patient, string text)
        {
            if (c.Told.Contains(about) || Speech.VoiceFor(p, NearestMedic(patient)) is not Character voice) { return; }
            if (Speech.Tell(voice, p, Word.Life, Topic.Medic, text, $"cwpcareword{patient.ID}{about}", 60f)) { c.Told.Add(about); }
        }

        /// <summary>
        /// From the triage's own call (Triage.CallOut) when no bot treats the patient but a player does: he is warned that the time
        /// runs out. True: said.
        /// </summary>
        internal static bool Warn(Character patient, double seconds)
        {
            if (!Settings.Medic || seconds > TooLate || PlayerWatch.HandsOn(patient) is not Character p || !Treatable(p, patient)) { return false; }
            return Speech.VoiceFor(p, NearestMedic(patient)) is Character voice && Speech.Tell(voice, p, Word.Life, Topic.Medic,
                Lines.Get("partner.care.late", "[player]，[patient]只剩大約 [sec] 秒，快！", ("player", p.DisplayName), ("patient", patient.DisplayName), ("sec", $"{System.Math.Max(5.0, seconds):0}")),
                $"cwpcarelate{patient.ID}", 45f);
        }

        /// <summary>A caregiver of ours in the patient's room: his second speaks for the medical side (null: anyone near does).</summary>
        private static Character NearestMedic(Character patient) =>
            Character.CharacterList.Where(b => Config.IsManagedBot(b) && b != patient && WorldState.IsCaregiver(b) && Speech.CanSpeak(b)).OrderBy(b => Vector2.DistanceSquared(b.WorldPosition, patient.WorldPosition)).FirstOrDefault();

        private static (string, string)[] Values(Character p, Character patient, string item) => new[] { ("player", p.DisplayName), ("patient", patient.DisplayName), ("item", item) };

        private static string ItemName(Identifier id) => ItemPrefab.Prefabs.TryGet(id, out ItemPrefab prefab) ? prefab.Name.Value : id.Value;
    }
}
