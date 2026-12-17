using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The crew's reserve of last doses (2.20.5). Next to Passengers.Ration in the first-aid postfix: when only
    /// <see cref="Settings.Reserve"/> of a medicine are left aboard (a reusable device never counts, nothing of it is used
    /// up: <see cref="MedicalKnowledge.IsReusable"/>), it goes only to a patient who needs it (<see cref="Needed"/>: in danger, down, serious by Neurotrauma's signs,
    /// a rescuer under a player's first-aid order, or for something not known to heal by itself:
    /// MedicalKnowledge.MinorHere). Others are told once what is kept and why. Escort passengers keep their own rationing.
    /// The counts aboard are taken in one look at the items once a second, for every medicine asked about the second
    /// before (one asked about for the first time is counted alone once).
    /// </summary>
    internal static partial class Watch
    {
        private const double CountTime = 1.0;
        private const float KeptSayEvery = 600f;

        private static Dictionary<Identifier, int> counted = new Dictionary<Identifier, int>();
        /// <summary>The medicines asked about since the last count (the next count covers them).</summary>
        private static readonly HashSet<Identifier> asked = new HashSet<Identifier>();
        private static double countedAt = double.NegativeInfinity;
        private static readonly HashSet<(Character, Identifier)> keptFor = new HashSet<(Character, Identifier)>();
        private static int keptTimes;

        private static void ResetReserve()
        {
            counted.Clear();
            asked.Clear();
            countedAt = double.NegativeInfinity;
            keptFor.Clear();
            keptTimes = 0;
        }

        /// <summary>How many are aboard (MedicalKnowledge.CountAboard), at most a second old.</summary>
        private static int Aboard(Identifier item)
        {
            double now = Timing.TotalTime;
            if (now < countedAt || now - countedAt >= CountTime)
            {
                counted = MedicalKnowledge.CountAboard(asked);
                asked.Clear();
                countedAt = now;
            }
            asked.Add(item);
            if (!counted.TryGetValue(item, out int n)) { counted[item] = n = MedicalKnowledge.CountAboard(item); }
            return n;
        }

        /// <summary>The patient needs whatever is left, whatever it is for (one look, not per item).</summary>
        private static bool InDanger(Character patient, Character user) =>
            Patients.IsUrgent(patient) || Triage.Critical(patient) || Triage.Serious(patient) || Ordered(user);

        /// <summary>
        /// The reserve would keep this item from the patient there (<paramref name="limb"/>: where it would go; null: the
        /// whole patient). For the reports: "只剩 1，留給危急的人" instead of "現在用不上".
        /// </summary>
        internal static bool Keeps(Character patient, Character user, Limb limb, Identifier item)
        {
            if (!On || Settings.Reserve <= 0 || patient?.CharacterHealth == null || Passengers.TreatedNow(patient)) { return false; }
            bool needed = Needed(InDanger(patient, user), patient.IsIncapacitated, false, false, MedicalKnowledge.MinorHere(patient.CharacterHealth, limb, item));
            return Kept(Aboard(item), Settings.Reserve, MedicalKnowledge.IsReusable(item), needed);
        }

        /// <summary>
        /// From FirstAidRules.CriticalTreatmentPostfix, after Passengers.Ration: drops the last doses aboard where the
        /// patient doesn't need them, and says so once per patient and item (the radio once in a while per item).
        /// </summary>
        internal static void Reserve(Character patient, Character user, CharacterHealth health, Limb limb, Dictionary<Identifier, float> suitability)
        {
            if (!On || Settings.Reserve <= 0 || suitability.Count == 0 || patient == null || Passengers.TreatedNow(patient)) { return; }
            // The cheap part first: most items aren't down to their last (asked every half second per rescuer).
            List<(Identifier Item, int Aboard)> last = null;
            foreach (var (item, value) in suitability)
            {
                if (value <= 0f) { continue; }
                int aboard = Aboard(item);
                if (Kept(aboard, Settings.Reserve, MedicalKnowledge.IsReusable(item), false)) { (last ??= new List<(Identifier, int)>()).Add((item, aboard)); }
            }
            if (last == null || patient.IsIncapacitated || InDanger(patient, user)) { return; }
            foreach (var (item, aboard) in last)
            {
                if (Needed(false, false, false, false, MedicalKnowledge.MinorHere(health, limb, item))) { continue; }
                suitability.Remove(item);
                if (keptFor.Add((patient, item))) { SayKept(patient, user, item, aboard); }
            }
        }

        private static void SayKept(Character patient, Character user, Identifier item, int aboard)
        {
            keptTimes++;
            string name = ItemPrefab.Prefabs.TryGet(item, out var prefab) ? prefab.Name.Value : item.Value;
            Log.Problem(LogArea.Medical, $"[CWP 觀察] {name} 船上只剩 {aboard}，留給危急的人：{patient.Name} 的傷會自己好、不危急，先不用", Color.Yellow);
            if (user == null || !Config.IsManagedBot(user) || !Speech.CanSpeak(user)) { return; }
            string who = user == patient ? "我" : patient.DisplayName;
            Speech.Say(user, Talk.Report, Topic.Medic, $"{name}只剩最後 {aboard} 個，先留給危急的人；{who}的傷不急，會自己好。", $"cwpreserve{item}", KeptSayEvery);
        }

        private static string ReserveSummary() =>
            Settings.Reserve <= 0 ? "最後的藥：不保留" : $"最後的藥：每樣留 {Settings.Reserve} 個給危急的人（留下 {keptTimes} 次）";
    }
}
