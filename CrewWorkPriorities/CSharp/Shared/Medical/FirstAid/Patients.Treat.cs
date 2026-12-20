using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The Treat kind's rules (2.21.0; board-solved since 2.22.6, the owner's own order deleted in 2.22.9, D1): who may take a
    /// patient (<see cref="WhyNotTreat"/>), the caregiver rows the smoke watch compares, the presence and grant of a Treat lease,
    /// and the first-aid target check's board rule. A player treating a patient who isn't urgent holds the task (no bot is
    /// granted it); an urgent one or one in arrest the bots keep treating whoever holds them. In the first-aid target check
    /// (FirstAidRules) a managed bot takes only its leased patient, itself, a life nobody holds (the safety net) and a life in
    /// its own room (the proximity net: an assist). The board's back-off is FailMemory's (Patients.Appraise.cs).
    /// </summary>
    internal static partial class Patients
    {
        /// <summary>A player within this distance (px, about 2 m) of a patient they are treating holds the task.</summary>
        private const float PlayerReach = 200f;
        /// <summary>The best medical skill below which caregivers="skill" says once that only basic first aid can be given.</summary>
        private const float BasicSkill = 40f;

        private static readonly Dictionary<(int Bot, int Hull), double> coverSaid = new Dictionary<(int, int), double>();
        private static bool basicSaid;

        private static void ResetTreat()
        {
            coverSaid.Clear();
            basicSaid = false;
        }

        /// <summary>The bot's rescue loop (the order's when it has one, else its own).</summary>
        internal static AIObjectiveRescueAll RescueAllOf(HumanAIController ai) =>
            ai?.ObjectiveManager.CurrentOrders.Select(o => o.Objective).OfType<AIObjectiveRescueAll>().FirstOrDefault() ?? ai?.ObjectiveManager.GetObjective<AIObjectiveRescueAll>();

        /// <summary>
        /// Why this bot can't take this patient's Treat task now (null: it can): the roster's free test (managed, at home,
        /// hands, no player order, not escaping, a tether), hurt or off duty itself, no rescue loop, doesn't know of them,
        /// passed over after a lease it didn't show up for, nothing it could give (the rescue gate), the home scope's gate.
        /// <paramref name="floor"/>: the life floor's pass (nobody passed this whole test: a tether doesn't refuse a life).
        /// </summary>
        internal static string WhyNotTreat(Character bot, Character p, HumanAIController ai, bool floor = false)
        {
            // 2.22.6 K1: the rules are codes (Patients.Bars.cs), their words CarePlan.BarWords (the 2.22.5 texts unchanged).
            var bar = Bar(bot, p, ai, floor, roster: true, cached: false, out string rosterWhy);
            return bar == TreatBar.None ? null : bar == TreatBar.Roster ? rosterWhy : CarePlan.BarWords(bar);
        }

        /// <summary>
        /// This second's caregiver rows for one patient (every managed bot; plain values for <see cref="CareOrder"/>);
        /// <paramref name="floor"/>: the life floor's pass.
        /// </summary>
        private static List<CareMember> CareRows(Character p, in WorkOffer offer, Dictionary<int, Character> byId, bool floor = false)
        {
            var rows = new List<CareMember>();
            bool life = offer.Class == WorkClass.Life;
            bool outsider = Outsider(p);
            foreach (var c in Character.CharacterList)
            {
                if (c == p || c.Removed || c.IsDead || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                byId[c.ID] = c;
                float seconds = HullChart.Seconds(c, p.CurrentHull);
                if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { seconds = Vector2.Distance(c.WorldPosition, p.WorldPosition) / HullGraph.DefaultSpeed; }
                // The mind's term only for a patient who can wait (a life is never a matter of mood).
                float term = life ? 0f : Minds.Term(c, offer, seconds);
                if (float.IsNaN(term) || float.IsInfinity(term)) { term = 0f; }
                bool caregiver = WorldState.IsCaregiver(c);
                bool firstAid = Config.GetProfile(c)?.FirstAid == true;
                // Only who the order could pick is looked at closely (the rescue gate's look-up is the costly part).
                bool relevant = caregiver || firstAid || (CaregiversBySkill && life);
                float distance = MedicDuty.RescueDistance(c, p);
                // At it is at the patient (holding them, or within the handoff range); on the way or fetching something isn't.
                var target = MedicDuty.RescueTarget(ai);
                int treating = target == null ? 0 : target != p ? target.ID : c.SelectedCharacter == p || distance <= HandoffRange ? p.ID : 0;
                rows.Add(new CareMember(c.ID, caregiver, c == WorldState.ActingMedic, firstAid, c.GetSkillLevel(Tags.MedicalSkill),
                    distance, seconds + term, treating, caregiver && MedicDuty.FreeFor(c, p),
                    relevant && WhyNotTreat(c, p, ai, floor) == null, !outsider || Passengers.MayTreat(c, p)));
            }
            return rows;
        }

        /// <summary>
        /// A player holds the task: treating a patient who isn't urgent and isn't in need of CPR, within reach. An urgent
        /// patient or one in arrest is never left to a player alone (the bots treat alongside: FirstAidRules.Held.cs).
        /// </summary>
        internal static bool PlayerHolds(Character p, out Character player)
        {
            player = PlayerWatch.Treating(p);
            if (player == null || player == p || IsUrgent(p) || Resuscitation.NeedsCpr(p)) { return false; }
            return Vector2.Distance(player.WorldPosition, p.WorldPosition) <= PlayerReach;
        }

        /// <summary>
        /// Treat's presence: the bot treats the patient (its current first aid is them), drags or holds them, or has them on
        /// its first-aid list and goes for something for them (its rescue of them has a step under way) or is treating itself
        /// or another life right now (so a caregiver busy with a dying stranger doesn't lose its lease in 3 s). When this
        /// patient's own life is at stake, only another life in their room counts (it is there for both); one elsewhere
        /// or itself doesn't hold the task, so the lease parks, the safety net opens and the order goes on. A patient its
        /// own first-aid check refuses (not on its list) is no presence: the lease parks and expires and goes to the next.
        /// </summary>
        internal static bool TreatPresent(Character bot, Character p)
        {
            if (bot == null || p == null || bot.Removed || bot.IsDead || p.Removed || bot.AIController is not HumanAIController ai) { return false; }
            var target = MedicDuty.RescueTarget(ai);
            if (target == p || bot.SelectedCharacter == p || Surgery.Dragging(bot, p)) { return true; }
            // Not even on its list (its own first-aid check refuses them): not present, the lease parks and goes to someone else.
            var all = RescueAllOf(ai);
            if (all == null || !all.Targets.Contains(p)) { return false; }
            if (all.Objectives.TryGetValue(p, out var rescue) && rescue != null && !rescue.Abandon && !rescue.IsCompleted && rescue.SubObjectives.Any()) { return true; }
            // Treating itself or another life right now, the patient next on its list (not an ordinary patient it picked instead).
            if (target == null) { return false; }
            if (!LifeAtStake(p)) { return target == bot || LifeAtStake(target); }
            return target != bot && LifeAtStake(target) && target.CurrentHull != null && target.CurrentHull == p.CurrentHull;
        }

        /// <summary>
        /// Granted (at the bot's Apply): the patient comes off its rescue loop's ignore list and onto its reports, the rescue
        /// gate's pause for the pair ends, and for a life the bot sorts again at once (never SortObjectives here).
        /// </summary>
        private static void TreatGranted(BoardLease lease)
        {
            var bot = lease?.Bot;
            var p = PatientOf(lease);
            if (bot?.AIController is not HumanAIController ai || p == null) { return; }
            if (RescueAllOf(ai) is AIObjectiveRescueAll all)
            {
                TaskSpawner.IgnoreList(all)?.Remove(p);
                all.ReportedTargets.Add(p);
            }
            RescueGate.ClearWait(bot, p);
            if (lease.Class == WorkClass.Life) { ai.SortTimer = 0f; }
        }

        /// <summary>
        /// The first-aid target check's board rule (Treat on): a managed bot may take this patient when it holds their Treat
        /// lease, nobody holds it (and no player treating a patient who isn't urgent holds them, <see cref="PlayerHolds"/>), it
        /// is itself, it is under a player's first-aid order, or the patient's life is at stake and the holder is parked
        /// (safety net) or the bot is near them (proximity net: an assist; their room, or within twice the handoff range so a
        /// patient on a doorway counts), or the bot has hold of them for this life (CPR, the drag to air) while the holder
        /// isn't there yet, or holds their Carry lease. Off: always.
        /// </summary>
        internal static bool TreatAllows(Character bot, Character p)
        {
            if (!WorkBoard.IsOn(WorkKind.Treat) || bot == null || p == null || bot == p || !Config.IsManagedBot(bot)) { return true; }
            if (bot.AIController is not HumanAIController ai || ai.ObjectiveManager.HasOrder<AIObjectiveRescueAll>()) { return true; }
            var lease = Leases.Holder(TreatKey(p));
            if (lease?.Bot == bot && bot != null) { return true; }
            // A player treating a patient who isn't urgent holds the task (BoardCare takes the lease off its bot): no bot takes them over.
            if (PlayerHolds(p, out _)) { return false; }
            if (lease?.Bot == null || lease.Bot.Removed || lease.Bot.IsDead) { return true; }
            if (Leases.Holder(new WorkKey(WorkKind.Carry, p.ID))?.Bot == bot) { return true; }
            if (LifeAtStake(p))
            {
                if (lease.State == LeaseState.Parked || Near(bot, p)) { return true; }
                // Crossing a doorway while dragging them to air, or at CPR from the next room: not dropped while the holder is away.
                if (bot.SelectedCharacter == p && MedicDuty.RescueTarget(ai) == p && !Near(lease.Bot, p)) { return true; }
            }
            // Lets go of a patient it held for first aid (vanilla makes the holder wait while someone else has hold of them); never
            // one it carries for a stretcher or a bed (Teamwork, Surgery).
            if (bot.SelectedCharacter == p && MedicDuty.RescueTarget(ai) == p && !Surgery.Dragging(bot, p)) { bot.DeselectCharacter(); }
            return false;
        }

        /// <summary>The proximity net's "near": the patient's room, or within twice the handoff range (a patient on a doorway).</summary>
        private static bool Near(Character bot, Character p) =>
            bot != null && ((bot.CurrentHull != null && bot.CurrentHull == p.CurrentHull) || Vector2.Distance(bot.WorldPosition, p.WorldPosition) <= HandoffRange * 2f);

        /// <summary>The bot holds this patient's Treat lease (Treat on): the first-aid check lets it through its "leave it to the medic" rule.</summary>
        internal static bool LeasedTo(Character bot, Character p) =>
            bot != null && p != null && WorkBoard.IsOn(WorkKind.Treat) && Leases.Holder(TreatKey(p))?.Bot == bot;

        /// <summary>
        /// For the smoke check (DevTest.CareSmoke): who the owner's order asked before the holder and why each didn't get it.
        /// 2.22.9 (D1): the owner's order is deleted (the board grants Treat), so nobody is asked in turn: always null. The
        /// smoke's sweep over it goes at the settle (NOTES-K2 §3), then this does.
        /// </summary>
        internal static IReadOnlyDictionary<int, string> PassedOver(Character p) => null;

        /// <summary>For the smoke check: the caregiver order for this patient on the rows of now (empty without a published task).</summary>
        internal static List<(int Id, CareStep Step)> LiveOrder(Character p, Dictionary<int, Character> byId)
        {
            if (!CareOffer(p, out var offer)) { return new List<(int, CareStep)>(); }
            var rows = CareRows(p, offer, byId);
            return CareOrder(new CarePatient(p.ID, offer.Class == WorkClass.Life, IsVipPatient(p) || IsUrgent(p), Outsider(p)), rows, CaregiversBySkill);
        }

        /// <summary>The Treat task's offer published this second (false: none).</summary>
        internal static bool CareOffer(Character p, out WorkOffer offer)
        {
            offer = default;
            if (p == null || !careOffers.TryGetValue(p.ID, out var v)) { return false; }
            offer = v.Offer;
            return true;
        }

        /// <summary>
        /// The minds' ask-cover (Minds strength above 0, the Cover kind on): a caregiver going to a patient in a room with a
        /// hostile it knows of asks for someone to come along, every second while it holds the patient there (one nobody
        /// armed could take is tried again the next second; a standing one follows its patient of now), and says so at most
        /// once a minute per room. The request itself is the minds' (Minds.KeepCover and Minds.AskCover through Voice, on
        /// the Treat task: one publisher); with nobody free the line says it goes alone.
        /// </summary>
        private static void AskCover(Character bot, Character p, in WorkOffer treat, double now)
        {
            if (Minds.Strength <= 0f || !WorkBoard.IsOn(WorkKind.Cover) || p.CurrentHull is not Hull hull) { return; }
            if (!WorldState.Intruders.Any(x => (x.CurrentHull ?? x.AnimController?.CurrentHull) == hull && Awareness.Knows(bot, Awareness.Kind.Intruder, x))) { return; }
            Minds.KeepCover(bot, treat, now);
            if (coverSaid.TryGetValue((bot.ID, hull.ID), out double said) && now - said < 60.0) { return; }
            if (coverSaid.Count > 64) { coverSaid.Clear(); }
            coverSaid[(bot.ID, hull.ID)] = now;
            Minds.Voice(bot, new MindVerdict(MindAct.AskCover, DeclineReason.Danger, "mind.askcover"), treat);
        }
    }
}
