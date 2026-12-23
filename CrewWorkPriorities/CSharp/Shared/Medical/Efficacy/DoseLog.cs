// 2.22.8 K6 (FIXPLAN-1218 §3.3 8M-1): the dose log. Until 2.22.7 only a player's own use of an item reached the log, so the
// order in which the bots gave medicine could not be audited after a round. Now every Item.ApplyTreatment by a managed bot (first
// aid, self-care, surgery: all go through the merged patch, TreatPatches.FirstPrefix) writes one Detail line under 給藥 before the
// item acts, and the live checks (8M-2, DoseLog.Checks.cs, DoseLog.Watch.cs) quote it. No switch: diagnostics only, the crew's
// behaviour does not read it (MemoSuitable reads the last dose time: 8M-11, behind <CareFixes memokey>).
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The dose log (8M-1) and the dose checks (8M-2): one line per bot treatment, a red line per broken rule.</summary>
    internal static partial class DoseLog
    {
        /// <summary>One logged dose.</summary>
        internal sealed class Entry
        {
            /// <summary>Who gave it and to whom.</summary>
            public Character Bot, Patient;
            /// <summary>The item given.</summary>
            public Identifier Item;
            /// <summary>The affliction it was for (MedicalKnowledge.IntendedFor; null: it treats nothing there).</summary>
            public Affliction For;
            /// <summary>That affliction's strength just before the item acted.</summary>
            public float Before;
            /// <summary>The limb as vanilla gave it (null: none).</summary>
            public Limb Limb;
            /// <summary>When (game seconds).</summary>
            public double At;
            /// <summary>The patient was in arrest, or critical, when it was given.</summary>
            public bool Arrest, Critical;
            /// <summary>The 8M-1 line itself (the checks quote it).</summary>
            public string Line;
        }

        /// <summary>The doses kept for the checks and the self-check (a ring, oldest overwritten).</summary>
        private const int Kept = 64;
        private static Entry[] ring => Mine.ring;
        private static ref int next => ref Mine.next;
        private static ref int count => ref Mine.count;
        /// <summary>Each patient's last dose (game seconds).</summary>
        private static Dictionary<Character, double> lastAt => Mine.lastAt;

        /// <summary>Bot doses logged this round.</summary>
        internal static int Logged { get => Mine.Logged; private set => Mine.Logged = value; }

        /// <summary>
        /// Above 0 inside a CWP objective's own item use that is no rescue (the blood test, the blood draw, a husk dose): check
        /// (2) judges the rescuer's choice, so it skips these (recheck 2, r2c-3). Set around the ApplyTreatment call (synchronous).
        /// </summary>
        internal static ref int OwnUse => ref Mine.OwnUse;

        /// <summary>Clears the round (Efficacy's module reset).</summary>
        internal static void Reset()
        {
            System.Array.Clear(ring, 0, ring.Length);
            next = count = 0;
            lastAt.Clear();
            Logged = 0;
            ResetChecks();
            ResetWatch();
        }

        /// <summary>When this patient was last given something by a bot (−infinity: never this round).</summary>
        internal static double LastDoseAt(Character patient) =>
            patient != null && lastAt.TryGetValue(patient, out double at) ? at : double.NegativeInfinity;

        /// <summary>The last logged line for this patient (null: none kept), for a check that has no dose of its own to quote.</summary>
        internal static string LastLineFor(Character patient)
        {
            for (int i = 1; i <= count; i++)
            {
                var e = ring[(next - i + Kept) % Kept];
                if (e != null && e.Patient == patient) { return e.Line; }
            }
            return null;
        }

        /// <summary>
        /// From TreatPatches.FirstPrefix (VeryHigh, before Neurotrauma's own prefix and before NeurotraumaCare moves a limbless
        /// treatment to the torso): a managed bot applies <paramref name="item"/> to <paramref name="patient"/>. Logs the line
        /// and runs the dose-time checks. Where bots are simulated only (the server, or single player).
        /// </summary>
        internal static void Note(Item item, Character user, Character patient, Limb limb)
        {
            if (!Config.Enabled || !Config.IsAuthority || item?.Prefab == null || user == null || patient?.CharacterHealth == null || patient.IsDead || !Config.IsManagedBot(user)) { return; }
            var health = patient.CharacterHealth;
            var id = item.Prefab.Identifier;
            var a = MedicalKnowledge.IntendedFor(health, id, limb, user);
            double now = GameClock.Now;
            var e = new Entry
            {
                Bot = user, Patient = patient, Item = id, For = a, Before = a?.Strength ?? 0f, Limb = limb, At = now,
                Arrest = Resuscitation.InArrest(patient), Critical = Triage.Critical(patient),
            };
            e.Line = LineOf(e, item, health);
            ring[next] = e;
            next = (next + 1) % Kept;
            if (count < Kept) { count++; }
            if (lastAt.Count > 128) { lastAt.Clear(); }
            lastAt[patient] = now;
            Logged++;
            Log.Detail(LogArea.Medical, e.Line, Color.LightBlue);
            CheckDose(e, health);
        }

        /// <summary>
        /// 「[CWP 給藥] Lindy → Player1（左腳）：Bandage 為 Fractured Limb 60（醫療 72／要求 40；危急、生命 35%）」: the skill
        /// the item's rows check (medical.xml's skill) or the item's own requirement, the patient's state and life.
        /// </summary>
        private static string LineOf(Entry e, Item item, CharacterHealth health)
        {
            var skill = Identifier.Empty;
            float need = e.For != null ? MedicalKnowledge.RowSkill(e.Item, e.For.Identifier, out skill) : 0f;
            if (need <= 0f) { need = OwnRequirement(item, out skill); }
            if (skill.IsEmpty) { skill = Tags.MedicalSkill; }
            string state = e.Arrest ? (Resuscitation.ArrestOf(e.Patient) ?? "停止") : e.Critical ? "危急" : null;
            string what = e.For != null ? $"{e.For.Prefab.Name.Value} {e.Before:0}" : "（沒有它治的病症）";
            return $"[CWP 給藥] {e.Bot.Name} → {e.Patient.Name}（{LimbWord(e.Limb)}）：{item.Name} 為 {what}" +
                $"（{MedicalKnowledge.SkillWord(skill)} {e.Bot.GetSkillLevel(skill):0}／要求 {need:0}；{(state != null ? $"{state}、" : "")}生命 {health.HealthPercentage:0}%）";
        }

        /// <summary>
        /// The item's own skill requirement (its components' RequiredSkills, which vanilla's ApplyTreatment rolls against:
        /// ItemComponent.DegreeOfSuccess, ds 224035-224056), the highest; 0 when none.
        /// </summary>
        private static float OwnRequirement(Item item, out Identifier skill)
        {
            skill = Identifier.Empty;
            float best = 0f;
            foreach (var component in item.Components)
            {
                foreach (var s in component.RequiredSkills)
                {
                    if (s.Level > best) { (skill, best) = (s.Identifier, s.Level); }
                }
            }
            return best;
        }

        /// <summary>"左腳"…, "全身" for none.</summary>
        private static string LimbWord(Limb limb)
        {
            if (limb == null) { return "全身"; }
            return MedicalKnowledge.MainLimb(limb.type) switch
            {
                LimbType.Head => "頭",
                LimbType.Torso => "軀幹",
                LimbType.LeftArm => "左手",
                LimbType.RightArm => "右手",
                LimbType.LeftLeg => "左腳",
                LimbType.RightLeg => "右腳",
                var other => other.ToString(),
            };
        }
    }
}
