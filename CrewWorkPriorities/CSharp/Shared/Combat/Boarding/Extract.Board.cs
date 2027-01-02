// 2.22.2 K3 (SPEC-2.22.2-ADDENDUM §20.2, rules of engagement §4.4 R11/R12): the Extract kind's callbacks (board-solved).
// A caregiver goes only into a room without an able hostile or under a Boarding holder's cover; otherwise an armed bot drags
// the patient out. The action is the escort objective for the patient (medic: treat in place or drag; guard: drag out).
// Ref R11, R12 (a caregiver only under cover; never a second casualty); Ref R19: AIObjectiveRescueAll.cs
// IsValidTarget, which refuses a patient in another team's sub (C23), so the extraction is its own kind (API use).
using Barotrauma;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The Extract kind on the work board (§20.2): who may go for the patient, at what cost, and what a grant does.</summary>
    internal static partial class Extract
    {
        /// <summary>Why a caregiver's cell waits (rule 1).</summary>
        private const string NoCover = "傷患房間有敵人，等房間清空或有人掩護";

        /// <summary>The Extract kind's spec: board-solved, one hand; the escort objective is its action (Escort.SendGuard).</summary>
        internal static KindSpec Spec() => new KindSpec(WorkKind.Extract)
        {
            Solver = KindSolver.Board,
            NeedOf = NeedOf,
            Cost = Cost,
            Appraise = Appraise,
            OnGrant = Granted,
            OnEnd = Ended,
        };

        /// <summary>The free test: far work, fit, no claim (caregivers may go: rule 1 decides in the cost).</summary>
        private static FreeNeed NeedOf(WorkOffer offer) => new FreeNeed(WorkKind.Extract, WorkClass.Life, float.NaN, null, FreeFlags.Far,
            FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.FireTeam | FreeClaims.Rescuer | FreeClaims.Buddy | FreeClaims.Breach);

        /// <summary>The bot's seconds to the patient (+infinity: infeasible).</summary>
        private static float Cost(Character bot, WorkOffer offer) =>
            Boarding.TenureHold(bot, offer.Key) == null && WhyNot(bot, offer, out float seconds) == null ? seconds : float.PositiveInfinity;

        /// <summary>
        /// §20.2's cells: not while the vessel fires; a managed, fit bot that isn't the patient; rule 1, a caregiver only into a
        /// room without an able hostile or under cover; rule 2, anyone else only armed; at home or at the vessel, a suit for a
        /// water leg. Null: feasible, <paramref name="seconds"/> its walk.
        /// </summary>
        private static string WhyNot(Character bot, in WorkOffer offer, out float seconds)
        {
            seconds = float.PositiveInfinity;
            var d = DownedOf(offer.Key);
            if (!Escort.Settings.Enabled || d == null || d.Patient.Removed || d.Patient.IsDead) { return "傷患不在了"; }
            if (d.Blocked) { return Boarding.Firing; }
            if (bot == null || bot == d.Patient || !Config.IsManagedBot(bot) || bot.IsIncapacitated) { return "不能派"; }
            if (Casualty.IsWounded(bot) || Triage.OffDuty(bot)) { return "自己受傷"; }
            var kit = Boarding.KitOf(bot);
            if (WorldState.IsCaregiver(bot))
            {
                var hull = d.Patient.CurrentHull ?? d.Patient.AnimController?.CurrentHull;
                bool covered = HostilesIn(hull, d.Patient) == 0 || CoverIn(hull) != null;
                if (!covered)
                {
                    if (d.Waiting.Count < 8) { d.Waiting.Add(bot); }
                    return NoCover;
                }
                d.Waiting.Remove(bot);
            }
            else if (!kit.Armed) { return "沒有有子彈的槍（只有醫官能空手去，且要有掩護）"; }
            return Boarding.Way(bot, d.Patient, d.Vessel, kit, out seconds);
        }

        /// <summary>A parked assignment or a handover is not a second guard.</summary>
        internal static bool GuardOnDuty(BoardLease lease) => lease != null && lease.Live && lease.Kind == WorkKind.Boarding &&
            lease.State is LeaseState.Travelling or LeaseState.Working;

        /// <summary>
        /// Covering fire (rule 1): a Boarding holder, conscious and armed, in <paramref name="hull"/> or a room next to it
        /// (null: none).
        /// </summary>
        private static Character CoverIn(Hull hull)
        {
            if (hull == null) { return null; }
            foreach (var lease in Leases.Table)
            {
                if (!GuardOnDuty(lease) || lease.Bot is not Character bot || !Config.IsManagedBot(bot)) { continue; }
                if (!Boarding.Adjacent(hull, bot.CurrentHull ?? bot.AnimController?.CurrentHull)) { continue; }
                if (lease.Objective is AIObjectiveEscort escort && escort.character == bot && escort.AvailableGuard) { return bot; }
            }
            return null;
        }

        /// <summary>The cell's appraisal: the walk, and the rescuer's risk to the patient and through the drag (Life cap).</summary>
        private static Appraisal Appraise(Character bot, WorkOffer offer)
        {
            // 2.22.8 K5 (FIXPLAN-1218 8C-5, covertenure): the holder keeps the extraction for its tenure.
            if (Boarding.TenureHold(bot, offer.Key) is string kept) { return Appraisal.Blocked(kept); }
            if (WhyNot(bot, offer, out float seconds) is string why) { return Appraisal.Blocked(why); }
            return Boarding.Appraised(bot, offer, seconds, offer.Stake.WorkSeconds);
        }

        /// <summary>
        /// Granted: the escort for the patient, as a medic (a caregiver: treat in place while the death clock is longer than the
        /// drag, else drag home) or as a guard (the extraction mode: drag him out, no fight); bound to the lease; the line.
        /// </summary>
        private static void Granted(BoardLease lease)
        {
            var d = DownedOf(lease.Key);
            if (!Escort.Settings.Enabled || d == null || d.Patient.Removed || d.Patient.IsDead)
            {
                Leases.Release(lease, LeaseEnd.Released, "傷患不在了");
                return;
            }
            bool medic = WorldState.IsCaregiver(lease.Bot);
            // Another grant may have interrupted the guard since the appraisal. Never cancel an ongoing drag here.
            var room = d.Patient.CurrentHull ?? d.Patient.AnimController?.CurrentHull;
            if (medic && HostilesIn(room, d.Patient) > 0 && CoverIn(room) == null)
            {
                if (d.Waiting.Count < 8) { d.Waiting.Add(lease.Bot); }
                Leases.Release(lease, LeaseEnd.Released, NoCover);
                return;
            }
            var objective = Escort.SendGuard(lease.Bot, d.Patient, medic, $"把 {d.Patient.Name} 從敵船拖出來", d.Vessel);
            if (objective == null)
            {
                Leases.Release(lease, LeaseEnd.Released, "派不出去");
                return;
            }
            Executor.Bind(lease, objective);
            Boarding.NoteCoverGrant(lease); // recheck 2 (r2a-5): a holder only once it was sent
            Grants++;
            d.Granted = true;
            d.Waiting.Remove(lease.Bot);
            var kit = Boarding.KitOf(lease.Bot);
            float risk = Boarding.RiskNow(lease);
            var hull = d.Patient.CurrentHull ?? d.Patient.AnimController?.CurrentHull;
            var sb = new StringBuilder($"{d.Patient.Name} 倒在敵船 {d.VesselName} {HullChart.RoomName(hull)}（敵人 {d.Hostiles}）→ {lease.Bot.Name} ");
            sb.Append(medic ? "去救" : "拖出來").Append('（');
            if (kit.Armour.Length > 0) { sb.Append(kit.Armour).Append('；'); }
            sb.Append($"自身風險 {risk:0.00}；離我們的船 {d.Drag:0} 秒）");
            if (d.Waiting.Count > 0) { sb.Append('｜').Append(Names(d.Waiting)).Append(" 等房間清空或有人掩護"); }
            Journal.Note(Tag, sb.ToString(), always: true);
            Speech.Say(lease.Bot, Talk.Report, Topic.Rescue, Lines.Get("vessel.extract", "我去把[name]從敵船拖回來！", ("name", d.Patient.DisplayName)),
                $"cwpextract{d.Patient.ID}", $"extract:{d.Patient.ID}", lease.Offer.Stake, 60f, crew: true);
        }

        /// <summary>Ended: the sortie ends (at home), or stays as the crew's own escort when the bot is already over there.</summary>
        private static void Ended(BoardLease lease, LeaseEnd end, string why) => Escort.EndBoardSortie(lease?.Bot, lease?.Objective, why, Boarding.Retreats(why), ordered: end == LeaseEnd.Ordered);

        /// <summary>"Lindy Hutchinson、Hal Planck" (living characters of the set).</summary>
        private static string Names(HashSet<Character> set)
        {
            var names = new List<string>();
            foreach (var c in set)
            {
                if (c != null && !c.Removed && !c.IsDead) { names.Add(c.Name); }
            }
            return string.Join("、", names);
        }

        /// <summary>
        /// Incidents.Crew's reason for a patient down on an enemy vessel (§20.2): "倒在敵船（拖出：Jina Mendez）",
        /// "倒在敵船（等掩護）" for a caregiver whose cell waits for cover, else "倒在敵船（沒人能去：…）" with the bot's own reason.
        /// </summary>
        internal static string WhyFor(Character bot, Character patient)
        {
            if (Leases.Holder(KeyOf(patient))?.Bot is Character holder) { return $"倒在敵船（拖出：{holder.Name}）"; }
            var d = patient != null && downed.TryGetValue(patient.ID, out var known) ? known : null;
            if (d == null) { return "倒在敵船（拖出還沒開始）"; }
            if (d.Waiting.Contains(bot)) { return "倒在敵船（等掩護）"; }
            var offer = new WorkOffer(KeyOf(patient), "", "", Boarding.LifeValue);
            return $"倒在敵船（沒人能去：{WhyNot(bot, offer, out _) ?? "等工作板派人"}）";
        }
    }
}
