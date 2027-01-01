using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The Standby kind (2.21.0), board-solved: Sub 0, a caregiver standing by its patients with nothing to give (MedBrief's
    /// standby, one key per caregiver, bound to its <see cref="AIObjectiveStandBy"/>); Sub 1, the hands kept back from the
    /// guns for damage control during battle stations (2.20.7's <see cref="ReserveFor"/> numbers as k keys, no objective),
    /// which the board gives to the best repair hands that are free. A holder of the damage reserve is never drafted to a
    /// post and stays free for ship and life work and for care (a medic holding either still treats a new patient:
    /// LeaseRules.BreaksReserve). The planner's seat count is 2.20.7's either way.
    /// </summary>
    internal static partial class Gunnery
    {
        /// <summary>Caregivers whose care standby is on the board.</summary>
        private static HashSet<Character> careKeys => Mine.careKeys;
        /// <summary>Damage-reserve keys published (1..k), and the last "待命（損管）" line.</summary>
        private static ref int reserveKeys => ref Mine.reserveKeys;
        private static ref string reserveNote => ref Mine.reserveNote;
        /// <summary>What the damage reserve is worth on the board (below a manned turret's hot value plus threat; a reserve yields to Ship and Life).</summary>
        private const float ReserveValue = 20f;
        /// <summary>What the care standby is worth (MedBrief's standby priority, as points).</summary>
        private const float CareValue = 44f;

        private static bool StandbyOn => WorkBoard.IsOn(WorkKind.Standby);

        /// <summary>Only a present hand on an active damage reserve may be counted as standing by.</summary>
        internal static bool OnDamageReserve(BoardLease lease) =>
            lease != null && lease.Live && lease.Kind == WorkKind.Standby && lease.Key.Sub == 1 &&
            lease.State != LeaseState.Parked && lease.Bot is Character bot && !bot.Removed && !bot.IsDead && !bot.IsIncapacitated;

        /// <summary>
        /// The damage reserve on the board during battle stations: keys (Standby, 1..k, 1), the ones above k resolved; with
        /// the kind on, a journal line whenever its holders change.
        /// </summary>
        private static void PublishReserve(int k)
        {
            if (!WorkBoard.Active || (k == 0 && reserveKeys == 0 && reserveNote == null))
            {
                reserveKeys = WorkBoard.Active ? reserveKeys : 0;
                reserveNote = null;
                return;
            }
            for (int i = 1; i <= k; i++)
            {
                Publish(new WorkOffer(new WorkKey(WorkKind.Standby, i, 1), "待命（損管）", "砲塔值班", ReserveValue, cls: WorkClass.Station,
                    continuity: Continuity.Continuous, ttl: OfferTtl));
            }
            for (int i = k + 1; i <= reserveKeys; i++) { Resolve(new WorkKey(WorkKind.Standby, i, 1), "不用留人"); }
            reserveKeys = k;
            if (!StandbyOn) { return; }
            try
            {
                var names = Leases.All().Where(OnDamageReserve).Select(l => l.Bot.Name).OrderBy(n => n).ToList();
                string note = k == 0 ? null : names.Count == 0 ? "沒有人（大家都在忙）" : string.Join("、", names);
                if (note != null && note != reserveNote) { Journal.Note(Journal.Board, $"待命（損管）：{note}"); }
                reserveNote = note;
            }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Standby, e); }
        }

        /// <summary>The bot holds the damage reserve (not parked): the planner never drafts it.</summary>
        internal static bool HoldsReserve(Character c)
        {
            if (c == null || !StandbyOn) { return false; }
            try { return Leases.All(c).Any(l => l.Kind == WorkKind.Standby && l.Key.Sub == 1 && l.State != LeaseState.Parked); }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Standby, e); return false; }
        }

        /// <summary>
        /// MedBrief: this caregiver stands by at <paramref name="place"/> (key (Standby, caregiver, 0), pinned to it); once the
        /// board grants it the lease is bound to its standby objective.
        /// </summary>
        internal static void CareStandby(Character medic, ISpatialEntity place, AIObjectiveManager manager)
        {
            if (medic == null || !WorkBoard.Active) { return; }
            var hull = (place as Item)?.CurrentHull ?? (place as Character)?.CurrentHull;
            Publish(new WorkOffer(new WorkKey(WorkKind.Standby, medic.ID, 0), $"待命（醫療，{medic.Name}）", "醫療回報", CareValue, siteHull: hull?.ID ?? 0,
                cls: WorkClass.Station, continuity: Continuity.Continuous, pinnedTo: medic.ID, ttl: OfferTtl));
            careKeys.Add(medic);
            WorkBoard.Guard(WorkKind.Standby, () => BindCare(medic, manager));
        }

        /// <summary>The caregiver no longer stands by (null: none does): its key resolved.</summary>
        internal static void CareStandbyOver(Character medic)
        {
            foreach (var c in careKeys.Where(c => medic == null || c == medic).ToList())
            {
                careKeys.Remove(c);
                Resolve(new WorkKey(WorkKind.Standby, c.ID, 0), "不用再待命");
            }
        }

        /// <summary>Binds the caregiver's care standby lease (if the board granted it) to its standby objective.</summary>
        private static void BindCare(Character medic, AIObjectiveManager manager)
        {
            var lease = Leases.Holder(new WorkKey(WorkKind.Standby, medic.ID, 0));
            var objective = manager?.Objectives.FirstOrDefault(o => o is AIObjectiveStandBy);
            if (lease != null && lease.Bot == medic && objective != null) { BindTo(lease, objective); }
        }

        /// <summary>Care: only the caregiver itself; damage: aboard, fit, not escaping, no Life/Ship lease, not on a fire team.</summary>
        private static FreeNeed StandbyNeed(WorkOffer offer) => offer.Key.Sub == 0
            ? new FreeNeed(WorkKind.Standby, WorkClass.Station, float.NaN, null, FreeFlags.None, FreeClaims.None)
            : new FreeNeed(WorkKind.Standby, WorkClass.Station, float.NaN, null, FreeFlags.Aboard | FreeFlags.MainSub,
                FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.Leased | FreeClaims.FireTeam);

        /// <summary>
        /// Care: 0 for its caregiver, never anyone else. Damage: first the hands the planner would never seat (a caregiver
        /// while MedicMayMan says no: 2.20.7's leftover), then the others; within each the better repair skill decides (100
        /// minus the higher of mechanical and electrical, as seconds); a gunner of any kind never. So the reserve doesn't
        /// take a hand the guns need and leave them a medic they can't use.
        /// </summary>
        private static float StandbyCost(Character bot, WorkOffer offer)
        {
            if (bot == null) { return float.PositiveInfinity; }
            if (offer.Key.Sub == 0) { return bot.ID == offer.PinnedTo ? 0f : float.PositiveInfinity; }
            // B15 (2.26.0): the last one is somebody his own profile seated (the doctor, 12-23): he lost the standby twice and got it back.
            if (posts.ContainsKey(bot) || KeepsSeat(bot) || bot == mate || IsGunner(bot)) { return float.PositiveInfinity; }
            float skill = Math.Max(bot.GetSkillLevel(MechanicalSkill), bot.GetSkillLevel(ElectricalSkill));
            float cost = Math.Max(0f, Math.Min(100f, 100f - skill));
            return NeverSeated(bot) ? cost : cost + 100f;
        }

        /// <summary>The planner would never seat this bot now: a caregiver while a medic may not man a turret (MedicMayMan).</summary>
        private static bool NeverSeated(Character bot)
        {
            if (!WorldState.IsCaregiver(bot)) { return false; }
            var crew = PostCrew();
            return !MedicMayMan(crew.Count(c => !WorldState.IsCaregiver(c)), SeriousPatient());
        }

        /// <summary>The planner seats a holder of the damage reserve (short of hands): the reserve lease goes, the board hands it on.</summary>
        private static void DropReserve(Character bot, string why)
        {
            if (bot == null || !StandbyOn) { return; }
            foreach (var l in Leases.All(bot).Where(l => l.Kind == WorkKind.Standby && l.Key.Sub == 1).ToList()) { Leases.Release(l, LeaseEnd.Released, why); }
        }

        /// <summary>Care: still standing by; damage: aboard (or at home) and not at a turret.</summary>
        private static bool StandbyPresent(BoardLease lease)
        {
            var bot = lease?.Bot;
            if (bot == null) { return false; }
            if (lease.Key.Sub == 0) { return MedBrief.StandbyPlace(bot) != null; }
            bool aboard = WorldState.IsAboard(bot, Submarine.MainSub) || HomeScope.IsAtHome(bot);
            return aboard && !posts.ContainsKey(bot) && !guns.Any(g => g.Controller?.Item != null && bot.IsAnySelectedItem(g.Controller.Item));
        }

        /// <summary>Granted: the care standby's lease bound to the caregiver's standby objective (the damage reserve has none).</summary>
        private static void StandbyGranted(BoardLease lease)
        {
            if (lease?.Bot == null || lease.Key.Sub != 0) { return; }
            BindCare(lease.Bot, ManagerOf(lease.Bot));
        }
    }
}
