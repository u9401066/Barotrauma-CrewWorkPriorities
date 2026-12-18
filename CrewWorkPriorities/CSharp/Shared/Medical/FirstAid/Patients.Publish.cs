using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The Treat publisher (2.21.0, once a second from Resuscitation.Update): every patient of the crew's care who is hurt
    /// (<see cref="Hurt"/>, the first-aid dispatch's own rule) and known to someone of the crew is a Treat task on the work
    /// board: Life when urgent or needing no item (CPR, air, the drag), Upkeep when only watched, Support otherwise; their
    /// death forecast as the clock; worth twice for whoever a mission needs; for a player, a player's task (no mind declines
    /// it). Resolved when healed, gone or dead. Published whenever the board computes (also in shadow); the caregivers are
    /// asked only while Treat is on (Patients.Treat.cs). Also the watch the smoke check reads: how long an urgent patient has
    /// had a free crewmate in the same room without anyone treating them.
    /// </summary>
    internal static partial class Patients
    {
        /// <summary>The live Treat tasks by patient id: the patient and the offer last published.</summary>
        private static readonly Dictionary<int, (Character Patient, WorkOffer Offer)> careOffers = new Dictionary<int, (Character, WorkOffer)>();
        private static readonly List<int> careGone = new List<int>();

        /// <summary>Per urgent patient: since when a free crewmate stood in the same room (NaN: none), when someone last treated them (NaN: nobody yet), who, and when first seen urgent.</summary>
        private static readonly Dictionary<Character, (double FreeSince, double TreatedAt, string Free, double FirstSeen)> nearWatch = new Dictionary<Character, (double, double, string, double)>();

        /// <summary>Forgets the board's medical state (round start, from Resuscitation.Reset).</summary>
        internal static void ResetBoard()
        {
            careOffers.Clear();
            careGone.Clear();
            nearWatch.Clear();
            orderWatch.Clear();
            ResetTreat();
            ResetDuplicates();
        }

        /// <summary>
        /// Hurt enough for first aid (the dispatch's rule, TaskSpawner.Targets, and the Treat publisher's): down, below the
        /// care threshold for this rescuer (any managed bot: null), something a known treatment covers (Neurotrauma), a
        /// serious sign at full vitality, or a player's call for first aid about them.
        /// </summary>
        internal static bool Hurt(Character c, Character rescuer, AIObjectiveManager manager = null) =>
            c != null && (c.IsIncapacitated || AIObjectiveRescueAll.GetVitalityFactor(c) < CareThreshold(manager, rescuer, c) ||
                MedicalKnowledge.NeedsCare(c) || Triage.Serious(c) || Awareness.Asked(c));

        /// <summary>Their life is at stake now: urgent, or needs no item to be helped (the Life class, the safety net).</summary>
        internal static bool LifeAtStake(Character c) => IsUrgent(c) || NeedsNoItem(c);

        /// <summary>The Treat task for this patient now (false: none: not a patient, not hurt, nobody of the crew knows, in a stasis bag).</summary>
        internal static bool TreatOffer(Character p, out WorkOffer offer)
        {
            offer = default;
            if (p == null || p.Removed || p.IsDead || !p.IsHuman || p.CharacterHealth == null) { return false; }
            var kind = KindOf(p);
            var care = CareOf(p);
            if (kind == PatientKind.None || care < CareLevel.Air || (care == CareLevel.Air && !AirLife(p)) || Triage.Held(p)) { return false; }
            if (!Hurt(p, null) || !Awareness.Known(Awareness.Kind.Patient, p)) { return false; }
            bool life = LifeAtStake(p);
            // 2.22.2 (K4, ADDENDUM §21.6 postbattlecare): after a battle a watched small wound is a Support task (the checklist's "treat everyone").
            var cls = life ? WorkClass.Life : Watch.WatchOnly(p) && !Triage.Serious(p) && !PostBattle.RaisesCare(p) ? WorkClass.Upkeep : WorkClass.Support;
            var outlook = Triage.Of(p);
            double clock = !double.IsInfinity(outlook.Death) ? outlook.Death : outlook.Unconscious;
            float value = (cls == WorkClass.Life ? 400f : cls == WorkClass.Support ? 40f : 10f) * (MissionCritical(p) ? 2f : 1f);
            var needs = WorkNeeds.BothHands | (kind == PatientKind.Player ? WorkNeeds.ForPlayer : WorkNeeds.None);
            float at = double.IsInfinity(clock) ? float.PositiveInfinity : (float)Math.Max(1.0, clock);
            // 2.22.6 (§3.2, <CareFixes explicitstakes>): the stake stated from Triage, S = 1 for every life; an acute
            // Neurotrauma sign without a forecast gets its short clock (APPROX A42), so the life isn't priced in points.
            Stake? stake = null;
            if (Fixes.CareExplicitStakes.On)
            {
                stake = StakeOf(p, cls == WorkClass.Life, outlook, value, out float stated);
                if (float.IsInfinity(at) && !float.IsInfinity(stated)) { at = Math.Max(1f, stated); }
            }
            offer = new WorkOffer(TreatKey(p), $"救治 {p.Name}", "急救規則", value, at, p.CurrentHull?.ID ?? 0, cls, needs, Continuity.Discrete, ttl: 3f, stake: stake);
            return true;
        }

        /// <summary>
        /// Once a second: publishes every Treat task (when the board computes), resolves the ones that are over, then (Treat
        /// on) asks the caregivers through the board, the 2.20.7 self-selection staying the fallback (WorkBoard.Guard).
        /// </summary>
        internal static void PublishCare(double now)
        {
            // The smoke check's watches: a failure there never costs the board's second or the CPR runner's after it.
            try
            {
                WatchNear(now);
                WatchCaregivers(now);
                if (OrderWatched) { WatchOrder(now); } else { orderWatch.Clear(); }
            }
            catch (Exception e) { ModLog.Error("Patients.Watch", e); }
            if (!WorkBoard.Active)
            {
                careOffers.Clear();
                CarePlan.Clear();
                return;
            }
            // 2.22.6 (§3.1, <CareFixes careplan>): the plans publish the Treat tasks (no LINQ); off, the 2.22.5 loop.
            try
            {
                if (Fixes.CareCarePlan.On) { CarePlan.Tick(now); }
                else
                {
                    CarePlan.Clear();
                    publishSeen.Clear();
                    foreach (var p in Character.CharacterList)
                    {
                        if (!BoardOffer(p, out var offer)) { continue; }
                        publishSeen.Add(p.ID);
                        PublishTreat(p, offer);
                    }
                    ResolveUnseen(publishSeen);
                }
            }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Treat, e); }
            // 2.22.6 (§3.3, <CareFixes rescueboard>): the board grants Treat; the owner's order runs only with it off.
            if (Fixes.CareRescueBoard.On) { WorkBoard.Guard(WorkKind.Treat, () => BoardCare(now), null); }
            else { WorkBoard.Guard(WorkKind.Treat, () => AssignCaregivers(now), null); }
        }

        /// <summary>
        /// The live Treat tasks, Life first, then by the shortest clock, then by patient id (the order the owner asks in).
        /// </summary>
        private static List<(Character Patient, WorkOffer Offer)> CareQueue() =>
            careOffers.Values.Where(v => v.Patient != null && !v.Patient.Removed)
                .OrderBy(v => (int)v.Offer.Class).ThenBy(v => v.Offer.Clock).ThenBy(v => v.Patient.ID).ToList();

        /// <summary>
        /// For the smoke check (DevTest.CareSmoke): every urgent patient of the crew's care, whether a free crewmate (fit,
        /// hands free, nothing urgent of its own, the patient's room without fire or hostiles) has stood in their room and
        /// since when, and when anyone last treated them (a rescue at them, CPR, a drag).
        /// </summary>
        private static void WatchNear(double now)
        {
            foreach (var gone in nearWatch.Keys.Where(c => c.Removed || c.IsDead).ToList())
            {
                // 2.21.1 (1g): an urgent patient lost while watched leaves its evidence before it is forgotten (Q4 writes the
                // words in Patients.Lost.cs, Q1 records them).
                if (gone.IsDead && nearWatch.TryGetValue(gone, out var last) && lostSaid.Add(gone.ID)) { Audit.Lost(gone, Audit.Mechanism.Treat, LostEvidence(gone, true, last.FreeSince, last.TreatedAt, last.FirstSeen, last.Free)); }
                nearWatch.Remove(gone);
            }
            foreach (var p in Character.CharacterList)
            {
                if (p.Removed || p.IsDead || !p.IsHuman || KindOf(p) == PatientKind.None || CareOf(p) < CareLevel.Full || !IsUrgent(p) || p.CurrentHull == null)
                {
                    nearWatch.Remove(p);
                    continue;
                }
                // First seen urgent: the clock of "nobody treats them" starts now (FirstSeen); TreatedAt only once someone does.
                if (!nearWatch.TryGetValue(p, out var w)) { w = (double.NaN, double.NaN, null, now); }
                if (BeingTreated(p)) { w.TreatedAt = now; }
                var free = FreeNear(p);
                if (free == null) { w.FreeSince = double.NaN; w.Free = null; }
                else if (double.IsNaN(w.FreeSince)) { w.FreeSince = now; w.Free = free.Name; }
                nearWatch[p] = w;
            }
        }

        /// <summary>Someone is treating them now: a crewmate's rescue at them, CPR in the last moments, a drag, or a player at them.</summary>
        private static bool BeingTreated(Character p)
        {
            if (Resuscitation.CprWithin(p, 1.5) || p.SelectedBy != null || Surgery.Operating(p)) { return true; }
            foreach (var c in Character.CharacterList)
            {
                if (c != p && c.AIController is HumanAIController ai && MedicDuty.RescueTarget(ai) == p) { return true; }
            }
            return false;
        }

        /// <summary>A managed bot in the patient's room that could treat them and isn't busy with anything urgent (null: none).</summary>
        private static Character FreeNear(Character p)
        {
            var hull = p.CurrentHull;
            if (hull.FireSources.Count > 0 || WorldState.Intruders.Any(x => (x.CurrentHull ?? x.AnimController?.CurrentHull) == hull)) { return null; }
            foreach (var c in Character.CharacterList)
            {
                if (c == p || c.CurrentHull != hull || !Config.IsManagedBot(c) || c.IsDead || c.IsIncapacitated || c.AIController is not HumanAIController ai) { continue; }
                var current = ai.ObjectiveManager.CurrentObjective;
                if (current != null && current is not AIObjectiveIdle && current is not AIObjectiveRescueAll && current.Priority >= 59f) { continue; }
                // Treating someone else (or itself) right now isn't free.
                if (MedicDuty.RescueTarget(ai) is Character other && other != p) { continue; }
                if (WhyNotTreat(c, p, ai) == null) { return c; }
            }
            return null;
        }

        /// <summary>
        /// For the smoke check: the urgent patients that have had a free crewmate in their room for over
        /// <paramref name="seconds"/> while nobody treated them for as long ("Carlton：Brady 在同一間有空 8 秒").
        /// </summary>
        internal static List<string> Unattended(double now, double seconds)
        {
            var list = new List<string>();
            foreach (var (p, w) in nearWatch)
            {
                // Untreated since first seen when nobody ever treated them.
                double untreated = now - (double.IsNaN(w.TreatedAt) ? w.FirstSeen : w.TreatedAt);
                if (double.IsNaN(w.FreeSince) || now - w.FreeSince <= seconds || untreated <= seconds) { continue; }
                list.Add($"{p.Name}（{UrgencyOf(p) ?? "危急"}，{Storage.HullName(p.CurrentHull)}）：{w.Free} 在同一間有空 {now - w.FreeSince:0} 秒，{untreated:0} 秒沒人處理");
            }
            return list;
        }

        /// <summary>The urgent patients being watched now (for the smoke check's count).</summary>
        internal static int Watched => nearWatch.Count;

        /// <summary>Per patient being treated: since when the caregiver order's pick isn't among the bots treating them, and the words.</summary>
        private static readonly Dictionary<Character, (double Since, string Text)> orderWatch = new Dictionary<Character, (double, string)>();

        /// <summary>
        /// For the smoke check, with caregivers="profile" and minds at strength 0: once a second, for every patient a managed
        /// bot treats (not under a player's order), whether the caregiver order's pick on this second's rows is among them.
        /// Board off this compares the pure order with what 2.20.7's own first-aid rules made the crew do; on, with what the
        /// leases and the target check made them do.
        /// </summary>
        private static void WatchOrder(double now)
        {
            foreach (var gone in orderWatch.Keys.Where(c => c.Removed || c.IsDead).ToList()) { orderWatch.Remove(gone); }
            Dictionary<int, Character> byId = null;
            foreach (var p in Character.CharacterList)
            {
                List<Character> treating = null;
                foreach (var c in Character.CharacterList)
                {
                    if (c == p || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai || MedicDuty.RescueTarget(ai) != p || ai.ObjectiveManager.HasOrder<AIObjectiveRescueAll>()) { continue; }
                    // Only those the precedence is about (caregivers, first-aiders): a drag to air or a rear aid brings others in by other rules.
                    if (!WorldState.IsCaregiver(c) && Config.GetProfile(c)?.FirstAid != true) { continue; }
                    (treating ??= new List<Character>()).Add(c);
                }
                if (treating == null || !TreatOffer(p, out var offer))
                {
                    orderWatch.Remove(p);
                    continue;
                }
                byId ??= new Dictionary<int, Character>();
                var order = CareOrder(new CarePatient(p.ID, offer.Class == WorkClass.Life, IsVipPatient(p) || IsUrgent(p), Outsider(p)), CareRows(p, offer, byId), false);
                if (order.Count > 0 && treating.Any(c => c.ID == order[0].Id))
                {
                    orderWatch.Remove(p);
                    continue;
                }
                string pick = order.Count == 0 ? "沒有人" : $"{(byId.TryGetValue(order[0].Id, out var who) ? who.Name : "?")}（{StepText(order[0].Step)}）";
                string text = $"{p.Name}：順序選 {pick}，在處理的是 {string.Join("、", treating.Select(c => c.Name))}";
                orderWatch[p] = (orderWatch.TryGetValue(p, out var w) ? w.Since : now, text);
            }
        }

        /// <summary>For the smoke check: the patients whose caregiver pick and the bots treating them have differed for over <paramref name="seconds"/>.</summary>
        internal static List<string> OrderDiffers(double now, double seconds) =>
            orderWatch.Values.Where(w => now - w.Since > seconds).Select(w => $"{w.Text}（{now - w.Since:0} 秒）").ToList();

        /// <summary>
        /// The caregiver order is being compared with what the crew does: caregivers="profile", minds at strength 0, and
        /// Treat not on (board off or shadow: 2.20.7's own rules decide, so the pure order is held to them).
        /// </summary>
        internal static bool OrderWatched => !CaregiversBySkill && Minds.Strength <= 0f && !WorkBoard.IsOn(WorkKind.Treat);
    }
}
