// 2.22.8 K6 (FIXPLAN-1218 §3.3 8M-2 (7), (8), 8M-5): the dose checks that need time. Every 5 s over our crew aboard (our sub
// or our station): (7) a temporary measure (a tourniquet, a chest needle) on for longer than it should be with nothing definitive
// planned, and the needle wearing off (needlec under 15) with its tamponade or pneumothorax there (a warning: 8M-5's renewal
// should have come); (8) with <CareFixes arrestfirst>, someone in arrest and the best medic still on other work after a grace.
// Print only when wrong. Neurotrauma CS ids (workshop 3744761298): XML/Afflictions/ItemDerived.xml:19 needlec, Extremities.xml:6
// tourniqueted, Heart.xml:5 tamponade, Lungs.xml:25 pneumothorax.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The dose checks watched over time (8M-2 (7), (8)).</summary>
    internal static partial class DoseLog
    {
        /// <summary>Seconds between the looks.</summary>
        private const double WatchStep = 5.0;
        /// <summary>
        /// How long a temporary measure may stay on with no definitive care planned: a tourniquet 5 min (Neurotrauma's gangrene
        /// starts after it; medical.xml's own note), a needle 10 min (one lasts about 11: needlec 100 at −0.15 a second).
        /// </summary>
        private const double TourniquetFor = 300.0, NeedleFor = 600.0;
        /// <summary>
        /// The needle is nearly gone below this (about 100 seconds left; 2.22.10.1: medical.xml's needlerenew rows renew it from
        /// 30 already, so a needle still below this after the grace was not renewed in time).
        /// </summary>
        private const float NeedleLow = 15f;
        /// <summary>
        /// The chest condition is there (recheck 2, r2c-4): below the levels the needle holds it at (pneumothorax about 15,
        /// tamponade about 5, ±0.5 a second: medical.xml), so the held level never reads as gone between two looks. Pneumothorax
        /// from the drain operation's from (5); tamponade from 1.
        /// </summary>
        private const float PneumothoraxThere = 5f, TamponadeThere = 1f;
        /// <summary>Seconds a worn needle with its affliction there is let be before the warning (a medic on the way).</summary>
        private const double NeedleGrace = 60.0;
        /// <summary>Seconds after an arrest begins the best medic may still be on other work (the board's next solve, the walk off a gun).</summary>
        private const double ArrestGrace = 20.0;

        private static readonly Identifier Tourniqueted = "tourniqueted".ToIdentifier(), NeedleC = "needlec".ToIdentifier(),
            Tamponade = "tamponade".ToIdentifier(), Pneumothorax = "pneumothorax".ToIdentifier(),
            TourniquetItem = "tourniquet".ToIdentifier(), NeedleItem = "needle".ToIdentifier();

        private static double nextWatch;
        /// <summary>Since when each (patient, state) has been on or wearing off (NaN-free: removed when it ends).</summary>
        private static readonly Dictionary<(Character, Identifier), double> since = new Dictionary<(Character, Identifier), double>();
        /// <summary>The (patient, state) episodes already reported (one line per episode).</summary>
        private static readonly HashSet<(Character, Identifier)> said = new HashSet<(Character, Identifier)>();
        /// <summary>
        /// Each crew member in arrest now: since when, and whether (8) spoke for this arrest (recheck 2, r2c-5: per patient, so
        /// an overlapping arrest has its own grace and its own line). Dropped when the patient no longer needs CPR.
        /// </summary>
        private static readonly Dictionary<Character, (double Since, bool Said)> arrests = new Dictionary<Character, (double, bool)>();
        /// <summary>Scratch: patients whose arrest ended.</summary>
        private static readonly List<Character> arrestGone = new List<Character>();
        /// <summary>Patients a chest needle was in while their tamponade or pneumothorax was there (review medical-5).</summary>
        private static readonly HashSet<Character> hadNeedle = new HashSet<Character>();

        /// <summary>Worn-needle warnings this round (not violations).</summary>
        internal static int Warnings { get; private set; }

        private static void ResetWatch()
        {
            nextWatch = 0.0;
            since.Clear();
            said.Clear();
            hadNeedle.Clear();
            arrests.Clear();
            Warnings = 0;
        }

        /// <summary>From Efficacy's module tick (each managed bot's update): every <see cref="WatchStep"/> s, the checks over time.</summary>
        internal static void Tick()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (!Cadence.Due(ref nextWatch, now, WatchStep)) { return; }
            try
            {
                // R37 nt-presence: the temporary-fix watch (7) reads Neurotrauma's own needle and code-driven afflictions
                if (NtBridge.Present) { WatchTemporary(now); }
                WatchArrest(now);
            }
            catch (System.Exception e) { ModLog.Error("DoseLog.Tick", e); }
        }

        /// <summary>(7) and the worn needle, for each of our crew aboard.</summary>
        private static void WatchTemporary(double now)
        {
            foreach (var c in Character.CharacterList)
            {
                if (!Patients.IsCrew(c) || !c.IsHuman || c.IsDead || c.Removed || c.CharacterHealth == null) { continue; }
                var place = Sides.PlaceOf(c);
                if (place != Place.Home && place != Place.Station) { Forget(c); continue; }
                var health = c.CharacterHealth;
                bool planned = Definitive(c);
                Temporary(c, Tourniqueted, TourniquetItem, MedicalKnowledge.StrengthAt(health, Tourniqueted, null) > 0f, TourniquetFor, planned, now, "止血帶");
                float needle = MedicalKnowledge.StrengthAt(health, NeedleC, null);
                // 2.22.10.1 leftover (2.22.10.2 K4): with <CareFixes wearoff> a needle whose held sign has a lapse clock has its
                // renewal planned by the deadline call (Triage.LapseOf: the Treat task turns Life, the player is told), so a long
                // needle is not "nothing planned". Off: LapseOf is null, as 2.22.10.1.
                Temporary(c, NeedleC, NeedleItem, needle > 0f, NeedleFor, planned || Triage.LapseOf(c) != null, now, "胸針");
                bool chest = MedicalKnowledge.StrengthAt(health, Tamponade, null) >= TamponadeThere ||
                    MedicalKnowledge.StrengthAt(health, Pneumothorax, null) >= PneumothoraxThere;
                // Review medical-5: only a needle that was in wears off; a patient who never had one isn't warned about it.
                // Recheck 2 (r2c-4): forgotten only once both the needle and the condition are gone.
                if (needle > 0f && chest) { hadNeedle.Add(c); }
                else if (needle <= 0f && !chest) { hadNeedle.Remove(c); }
                WornNeedle(c, chest && hadNeedle.Contains(c) && needle < NeedleLow, needle, now);
            }
        }

        /// <summary>
        /// One temporary measure on one patient: on longer than <paramref name="limit"/> with nothing definitive planned → (7).
        /// <paramref name="planned"/>: definitive care (<see cref="Definitive"/>), or for the needle its renewal on a deadline.
        /// </summary>
        private static void Temporary(Character c, Identifier state, Identifier item, bool on, double limit, bool planned, double now, string word)
        {
            var key = (c, state);
            if (!on)
            {
                since.Remove(key);
                said.Remove(key);
                return;
            }
            if (!since.TryGetValue(key, out double from)) { since[key] = from = now; }
            if (planned || now - from < limit || !said.Add(key)) { return; }
            Violation(7, c, item, $"{c.Name} 的{word}已經 {(now - from) / 60.0:0} 分鐘，沒有手術或後續處置的計畫", LastLineFor(c));
        }

        /// <summary>The needle wears off with its tamponade or pneumothorax there for longer than the grace: a warning (8M-5).</summary>
        private static void WornNeedle(Character c, bool worn, float needle, double now)
        {
            var key = (c, Tamponade);
            if (!worn)
            {
                since.Remove(key);
                said.Remove(key);
                return;
            }
            if (!since.TryGetValue(key, out double from)) { since[key] = from = now; }
            if (now - from < NeedleGrace || !said.Add(key)) { return; }
            Warnings++;
            string clock = Triage.LapseOf(c) is Triage.Lapse l ? $"，約 {l.Seconds:0} 秒後{l.Sign}危急" : "";
            Log.Problem(LogArea.Medical, $"[CWP 給藥] 提醒：{c.Name} 的胸針快沒了（{needle:0}），心包填塞或氣胸還在，{(now - from):0} 秒沒有人換{clock} ← {LastLineFor(c) ?? "（這個病人沒有給藥紀錄）"}", Color.Orange);
        }

        /// <summary>The definitive care is under way or planned: an operation, a bed job, or the care plan's operate step.</summary>
        private static bool Definitive(Character c)
        {
            if (!Surgery.Settings.Operate || Surgery.Operating(c) || Surgery.JobOf(c) != null) { return true; }
            if (CarePlan.Of(c) is not CarePlan.Plan plan) { return false; }
            if (plan.Next == CareStep.Operate) { return true; }
            foreach (var row in plan.Steps) { if (row.Step == CareStep.Operate) { return true; } }
            return false;
        }

        private static void Forget(Character c)
        {
            since.Remove((c, Tourniqueted));
            since.Remove((c, NeedleC));
            since.Remove((c, Tamponade));
            hadNeedle.Remove(c);
        }

        /// <summary>
        /// (8) With arrestfirst: someone of the crew aboard needs CPR (Resuscitation.NeedsCpr), nobody holds their Treat lease or
        /// does CPR on them, and after <see cref="ArrestGrace"/> s the best medic where they are (Resuscitation.TopMedic) holds
        /// work below Life and Ship (a gun, a watch, a craft, a chore) without a player's order. Once per arrest, each patient on
        /// its own clock (recheck 2, r2c-5).
        /// </summary>
        private static void WatchArrest(double now)
        {
            if (!Fixes.CareArrestFirst.On || !Resuscitation.AnyCrewArrest())
            {
                arrests.Clear();
                return;
            }
            arrestGone.Clear();
            foreach (var c in arrests.Keys) { if (!CrewArrest(c)) { arrestGone.Add(c); } }
            for (int i = 0; i < arrestGone.Count; i++) { arrests.Remove(arrestGone[i]); }
            foreach (var patient in Character.CharacterList)
            {
                if (!CrewArrest(patient)) { continue; }
                if (!arrests.TryGetValue(patient, out var arrest)) { arrests[patient] = arrest = (now, false); }
                if (arrest.Said || now - arrest.Since < ArrestGrace) { continue; }
                // Review medical-3/4: the patient needs CPR and is aboard; the top medic is one where the patient is; not when the
                // board already sent someone (the patient's Treat lease is held) or someone is doing CPR on them now.
                if (Leases.Holder(Patients.TreatKey(patient)) is BoardLease { Live: true } || PlayerWatch.Treating(patient) != null) { continue; }
                var medic = Resuscitation.TopMedic(patient);
                if (medic?.AIController is not HumanAIController ai || ai.ObjectiveManager.CurrentOrder != null) { continue; }
                var lease = Leases.Of(medic);
                if (lease == null || lease.Class == WorkClass.Life || lease.Class == WorkClass.Ship) { continue; }
                arrests[patient] = (arrest.Since, true);
                Violation(8, patient, Identifier.Empty, $"{patient.Name} {Resuscitation.ArrestOf(patient) ?? "心跳停止"} {now - arrest.Since:0} 秒，醫療最高的 {medic.Name}（醫療 {medic.GetSkillLevel(Tags.MedicalSkill):0}）還在做 {lease.Key.Kind}",
                    LastLineFor(patient));
            }
        }

        /// <summary>One of our crew aboard our sub or station who needs CPR now (Resuscitation.CrewNeedingCpr's test, per patient).</summary>
        private static bool CrewArrest(Character c)
        {
            if (c == null || c.Removed || !Patients.IsCrew(c) || !c.IsHuman || !Resuscitation.NeedsCpr(c)) { return false; }
            var place = Sides.PlaceOf(c);
            return place == Place.Home || place == Place.Station;
        }
    }
}
