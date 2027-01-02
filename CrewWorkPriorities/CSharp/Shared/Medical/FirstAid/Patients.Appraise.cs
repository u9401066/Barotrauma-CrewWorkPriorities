// contract 2.22.6 C0 (SPEC-2.22.6 §3.3, §4.3); filled by K1. Frozen: the names and signatures, and the wiring in App/BoardKinds.cs,
// which defines each board spec after the kind's owner spec, so the board spec is asked first and holds only while its When
// (<CareFixes rescueboard>) does; off, the owner specs of 2.22.5 stand. Hot path (tools/hotpaths.txt): Appraise has no LINQ, no
// lambda, no allocation of its own (a one-entry memo: the clearing asks a kind's Cost and then its Appraise for the same bot
// and offer in the same frame, WorkBoard.Clearing.BidWith). Ref R64 (vanilla Item.ApplyTreatment / DegreeOfSuccess) and R65
// (NT GetSkillRequirementMet) are in CareStakes.SkillChance; Ref R67 (vanilla Character.CanRunWhileDragging, Character.cs
// :2306-2312 at v1.15.40.0: no running while dragging an incapacitated body) is why the drag isn't timed at running speed.
// Ref R69 (vanilla AIObjectiveRescueAll.cs :25, :149, :177-215: the treatment threshold and the AI's valid targets): the
// Treat appraisal keeps 2.22.5's rules (WhyNotTreat's codes) on top of them, unchanged.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Treat, Carry and SeekCare on the board (2.22.6 §3.3, C3): their appraisal, free test and board-solved specs.</summary>
    internal static partial class Patients
    {
        /// <summary>One patient's Treat appraisals of the last solve (the plan's reason when nobody can go, §3.1).</summary>
        internal sealed class TreatTally
        {
            /// <summary>The solve's game time.</summary>
            public double At;
            /// <summary>The solve's number (WorkBoard.Solves; LastOthers reads only the solve just before, 2.22.6 recheck r2a-1).</summary>
            public int Solve = -1;
            /// <summary>Bots appraised, feasible, and stopped by the rescue gate (nothing usable).</summary>
            public int Asked, Feasible, Gate;
            /// <summary>The first bot the rescue gate stopped (the Missing block's words are its, RescueGate.Explain).</summary>
            public Character GateBot;
            /// <summary>The first block of the solve (its words).</summary>
            public string First;
            /// <summary>Bots let through this solve only by the life floor (their Treat back-off set aside).</summary>
            public int FloorPass;
            /// <summary>
            /// The last solve's feasible bots other than those the floor let through (-1: no last solve). 2.22.6 review
            /// (care-3): 0 opens the life floor for a Life patient, as 2.21.1's floor pass did (one solve later: APPROX A59).
            /// </summary>
            public int LastOthers = -1;
        }

        /// <summary>A block for a medical offer the appraisal doesn't know.</summary>
        private const string NotMedical = "不是醫療工作";
        /// <summary>The stretcher's 2.20.7 rule: a caregiver stays with the patients (Teamwork's helper pick).</summary>
        private const string CaregiverStays = "醫官留著治人";
        /// <summary>Seconds a tally counts as this solve's (the clearing runs once a second).</summary>
        private const double TallyFresh = 1.5;

        /// <summary>The tallies by patient id (reused).</summary>
        private static Dictionary<int, TreatTally> tallies => Mine.tallies;
        /// <summary>The last appraisal (the clearing's Cost and Appraise ask the same pair in the same frame).</summary>
        private static ref Character memoBot => ref Mine.memoBot;
        private static ref WorkKey memoKey => ref Mine.memoKey;
        private static ref double memoAt => ref Mine.memoAt;
        private static ref Appraisal memo => ref Mine.memo;

        /// <summary>
        /// A bot's appraisal of a Treat, Carry or SeekCare offer (§3.3): the failure memory, the old "why not" rules as blocks
        /// (their words CarePlan.BarWords), then τ (the walk and the skill's expected extra uses, CareStakes.TreatSeconds) and
        /// the hazard map's risk to the patient's room. The roster's free test is the board's (NeedOf).
        /// </summary>
        internal static Appraisal Appraise(Character bot, WorkOffer offer)
        {
            double now = GameClock.Now;
            if (bot == memoBot && now == memoAt && offer.Key.Equals(memoKey)) { return memo; }
            Appraisal a;
            if (bot == null) { a = Appraisal.Blocked(CarePlan.BarWords(TreatBar.Unable)); }
            else if (offer.Key.Kind == WorkKind.Treat) { a = AppraiseTreat(bot, offer, now); }
            else if (offer.Key.Kind == WorkKind.Carry) { a = AppraiseCarry(bot, offer, now); }
            else if (offer.Key.Kind == WorkKind.SeekCare) { a = AppraiseSeek(bot); }
            else { a = Appraisal.Blocked(NotMedical); }
            memoBot = bot;
            memoKey = offer.Key;
            memoAt = now;
            memo = a;
            return a;
        }

        /// <summary>
        /// The free test of a medical offer for the board (§3.3 step 2): Treat as WhyNotTreat asked it (aboard, both hands, not
        /// escaping; the board adds the life floor itself), SeekCare as the wounded bot itself (under an order too), else the
        /// roster's default.
        /// </summary>
        internal static FreeNeed NeedOf(WorkOffer offer)
        {
            var site = Leases.HullOf(offer.SiteHull);
            if (offer.Key.Kind == WorkKind.SeekCare) { return new FreeNeed(WorkKind.SeekCare, offer.Class, float.NaN, site, FreeFlags.AllowOrdered, FreeClaims.None); }
            if (offer.Key.Kind != WorkKind.Treat) { return FreeNeed.For(offer); }
            return new FreeNeed(WorkKind.Treat, offer.Class == WorkClass.Life ? WorkClass.Life : WorkClass.Support, float.NaN, site,
                FreeFlags.Aboard | FreeFlags.BothHands, FreeClaims.Escape);
        }

        /// <summary>Treat, board-solved (§3.3): the owner spec's presence and grant, the board's pick, FailMemory's back-off.</summary>
        public static KindSpec TreatBoardSpec() => new KindSpec(WorkKind.Treat)
        {
            Solver = KindSolver.Board,
            ParkCap = false,
            SharedObjective = true,
            NeedOf = NeedOf,
            Appraise = Appraise,
            Cost = BoardCost,
            Present = TreatBoardPresent,
            OnGrant = TreatBoardGranted,
            OnEnd = TreatBoardEnded,
        };

        /// <summary>
        /// Carry, board-solved (§3.3): the stretcher's executor is K3's Teamwork.CarryAct; its end Teamwork.CarryEnded. 2.22.9
        /// (D1): once the actuator can't make the stretcher (three misses in a row) Carry is handed to vanilla for the round
        /// (WorkBoard.Isolate: the kind isn't on, so nothing is granted); the owner spec and the scan's own pick are deleted.
        /// </summary>
        public static KindSpec CarryBoardSpec() => new KindSpec(WorkKind.Carry)
        {
            Solver = KindSolver.Board,
            Appraise = Appraise,
            Cost = BoardCost,
            Act = Teamwork.CarryAct,
            OnGrant = CarryNotStarted,
            OnEnd = Teamwork.CarryEnded,
        };

        /// <summary>
        /// A Carry grant the actuator could not start (CarryAct found nothing to do, or the stretcher wasn't made): the lease is
        /// released at once, as BoardJobs.Act does, so no carrier is counted without a drag (2.22.6 recheck r2b-1).
        /// </summary>
        private static void CarryNotStarted(BoardLease lease)
        {
            if (lease != null && lease.Live) { Leases.Release(lease, LeaseEnd.Released, "搬運條件不成立"); }
        }

        /// <summary>SeekCare, board-solved and pinned to the wounded bot (§3.3): granted, its seek objective is bound.</summary>
        public static KindSpec SeekCareBoardSpec() => new KindSpec(WorkKind.SeekCare)
        {
            Solver = KindSolver.Board,
            ParkCap = false,
            NeedOf = NeedOf,
            Appraise = Appraise,
            Cost = BoardCost,
            OnGrant = SeekGranted,
        };

        /// <summary>The bid with &lt;BoardFixes lives&gt; off (the base neutral bid): the appraisal's seconds, +infinity when blocked.</summary>
        private static float BoardCost(Character bot, WorkOffer offer)
        {
            var a = Appraise(bot, offer);
            return a.Feasible ? a.Seconds : float.PositiveInfinity;
        }

        /// <summary>One patient's tally for this solve (reset at a new solve).</summary>
        private static TreatTally Tally(int patient, double now)
        {
            if (!tallies.TryGetValue(patient, out var t))
            {
                if (tallies.Count > 64) { tallies.Clear(); }
                tallies[patient] = t = new TreatTally();
            }
            if (t.At != now)
            {
                // 2.22.6 recheck r2a-1: the previous solve's count however far back it ran (solves can be solvemax apart with
                // <BoardFixes events> on), not a wall-clock window; the time bound only drops a count of an earlier round.
                int solve = WorkBoard.Solves;
                bool previous = t.Asked > 0 && t.Solve == solve - 1 && now - t.At <= Math.Max(1f, Fixes.SolveMax.Value) + TallyFresh;
                t.LastOthers = previous ? t.Feasible - t.FloorPass : -1;
                t.Solve = solve;
                t.At = now;
                t.Asked = t.Feasible = t.Gate = t.FloorPass = 0;
                t.GateBot = null;
                t.First = null;
            }
            return t;
        }

        /// <summary>
        /// The patient's tally of the last solve (null: not appraised by the board in this or the previous solve, nor within a
        /// second and a half). 2.22.6 recheck 3 (r3a-3): the same solve rule as LastOthers, so the plan's reason doesn't flicker
        /// between solves that run solvemax apart; the time bound only drops a tally of an earlier round.
        /// </summary>
        internal static TreatTally TallyOf(Character p)
        {
            if (p == null || !tallies.TryGetValue(p.ID, out var t)) { return null; }
            double age = GameClock.Now - t.At;
            if (age <= TallyFresh) { return t; }
            // 2.22.6 recheck 4 (r4a-4): this solve or the previous one exactly (the solve count starts again each round, so an
            // earlier round's higher count is never taken for this one's).
            int solves = WorkBoard.Solves;
            return (t.Solve == solves || t.Solve == solves - 1) && age <= Math.Max(1f, Fixes.SolveMax.Value) + TallyFresh ? t : null;
        }

        /// <summary>
        /// A Treat appraisal: blocked by the first rule that bars the bot (§3.3 steps 1, 3–5), else τ = walk + WorkTreat ×
        /// (1/P − 1) with P from the next step's remedy skill (§3.2), less HolderGrace for a bot that treats the patient through
        /// vanilla without the lease (the 2.21 stickiness, audit risk 4), and the hazard map's risk.
        /// </summary>
        private static Appraisal AppraiseTreat(Character bot, in WorkOffer offer, double now)
        {
            var p = Target(offer.Key);
            if (p == null || p.Removed || p.IsDead) { return Appraisal.Blocked(CarePlan.BarWords(TreatBar.Gone)); }
            var t = Tally(p.ID, now);
            t.Asked++;
            string block = TreatBlock(bot, p, offer, now, t);
            if (block != null)
            {
                t.First ??= block;
                return Appraisal.Blocked(block);
            }
            var w = Weights.Default;
            bool running = offer.Class == WorkClass.Life;
            var hull = p.CurrentHull;
            float walk = ApproachSeconds(bot, hull, p.WorldPosition, running, out bool exact);
            float tau = TreatmentSeconds(bot, p, running, walk);
            if (Leases.Holder(offer.Key)?.Bot != bot && bot.AIController is HumanAIController ai && (MedicDuty.RescueTarget(ai) == p || bot.SelectedCharacter == p))
            {
                tau = Math.Max(0f, tau - w.HolderGrace);
            }
            if (hull == null)
            {
                t.Feasible++;
                return new Appraisal(tau, exact, 0f, default, 0f, 0f);
            }
            var parts = HazardMap.Appraise(bot, hull.ID, w.WorkTreat, running, false, out string hard);
            if (hard != null) { t.First ??= hard; }
            else { t.Feasible++; }
            return new Appraisal(tau, exact, Risk.Combine(parts), parts, 0f, 0f, 0, hard);
        }

        /// <summary>Walk, expected retries and any handoff for the primary Treat lease. Nearby first aid stays available.</summary>
        internal static float TreatmentSeconds(Character bot, Character p, bool life, float walk)
        {
            var w = Weights.Default;
            float skill = bot.GetSkillLevel(Tags.MedicalSkill);
            float required = CarePlan.SkillOf(p, out bool ntRule);
            float chance = CareStakes.SkillChance(skill, required, ntRule, w);
            if (Fixes.CareArrestFirst.On)
            {
                // APPROX A-8.K6a: only a patient who actually needs CPR uses the CPR chance.
                if (Resuscitation.NeedsCpr(p)) { chance = Math.Min(chance, Resuscitation.CprChance(bot)); }
                else if (life && skill < BasicSkill && !p.IsIncapacitated && Triage.VitalsOf(p).Arrest &&
                    Resuscitation.RespiratoryArrest(p) && !Resuscitation.Ventilated(p))
                {
                    // APPROX: a basic helper's ordinary oxygen bag buys time but cannot end the arrest. The next
                    // caregiver still needs a full treatment interval, independent of the helper's bag skill.
                    // Price that handoff once. A distant medic can lose, and TreatAllows keeps nearby aid available.
                    walk += w.WorkTreat;
                }
            }
            return CareStakes.TreatSeconds(walk, chance, w);
        }

        /// <summary>
        /// The first rule that bars the bot from the patient's Treat task (null: none): the failure memory (not its holder), then
        /// <see cref="Verdict"/> (the caregiver rule of the mode, profile: caregivers and first-aiders only, skill: anyone fit for
        /// a life; WhyNotTreat's rules with the cached rescue gate; the passengers' rule). The Treat back-off (its own sub-key,
        /// BackOffKey) is one of WhyNotTreat's rules; it never holds the life floor (treatbackoff, always on since 2.22.9): a
        /// Life patient for whom the last solve found no other feasible bot (2.22.6 review care-3, 2.21.1 T).
        /// </summary>
        private static string TreatBlock(Character bot, Character p, in WorkOffer offer, double now, TreatTally t)
        {
            bool holder = Leases.Holder(offer.Key)?.Bot == bot;
            if (!holder && FailMemory.Holds(bot, offer.Key, now) is string kept) { return kept; }
            // 2.22.6 recheck r2a-1: the lease's holder is never backed off its own patient (as FailMemory above), so a carer
            // the floor let through is not dropped on the way when the floor closes behind it.
            bool floor = holder || (offer.Class == WorkClass.Life && t.LastOthers == 0);
            var bar = Verdict(bot, p, offer.Class == WorkClass.Life, floor);
            if (bar == TreatBar.Gate)
            {
                t.Gate++;
                t.GateBot ??= bot;
            }
            if (bar != TreatBar.None) { return CarePlan.BarWords(bar); }
            if (floor && BackedOff(bot, p)) { t.FloorPass++; }
            return null;
        }

        /// <summary>
        /// The caregiver rule of the mode (§3.3 step 3): a caregiver or a bot with the first-aid profile; in skill mode anyone
        /// for a life. Also who may take a made life-saver out of a fabricator (2.22.6 review supplies-2).
        /// </summary>
        internal static bool MayTreatAtAll(Character bot, bool life) =>
            bot != null && (WorldState.IsCaregiver(bot) || Config.GetProfile(bot)?.FirstAid == true || (CaregiversBySkill && life));

        /// <summary>The sub-key of a patient's Treat key that holds the Treat back-off (never offered or leased; RescueGate's pause is 1, the fetch 2).</summary>
        internal const int BackOffSub = 3;

        /// <summary>
        /// The failure memory's key of the Treat back-off on <paramref name="p"/>: a sub-key, so the lease core and the board's
        /// cell (which read the offer's own key) never hold it; only WhyNotTreat's back-off rule does, with its life floor.
        /// </summary>
        internal static WorkKey BackOffKey(Character p) => new WorkKey(WorkKind.Treat, p?.ID ?? 0, BackOffSub);

        /// <summary>
        /// A Carry appraisal (§3.3): not the patient, not a caregiver (the stretcher's rule: a medic stays with the patients),
        /// fit; τ = the walk to the patient (the drag to the destination is the stake's WorkCarry for every bot, at walking
        /// speed, Ref R67, APPROX A48: the destination is Teamwork's), and the hazard map's risk to the patient's room.
        /// </summary>
        private static Appraisal AppraiseCarry(Character bot, in WorkOffer offer, double now)
        {
            var p = Target(offer.Key);
            if (p == null || p.Removed || p.IsDead) { return Appraisal.Blocked(CarePlan.BarWords(TreatBar.Gone)); }
            if (bot == p) { return Appraisal.Blocked(CarePlan.BarWords(TreatBar.Self)); }
            if (Leases.Holder(offer.Key)?.Bot != bot && FailMemory.Holds(bot, offer.Key, now) is string kept) { return Appraisal.Blocked(kept); }
            if (WorldState.IsCaregiver(bot)) { return Appraisal.Blocked(CaregiverStays); }
            if (Teamwork.PressureEmergency(p) && (!Teamwork.PressureReady(bot) || !Teamwork.CanEvacuate(bot, p, Teamwork.PressureExit(p))))
            {
                return Appraisal.Blocked("水壓");
            }
            if (Casualty.IsWounded(bot)) { return Appraisal.Blocked(CarePlan.BarWords(TreatBar.Wounded)); }
            if (Triage.OffDuty(bot)) { return Appraisal.Blocked(CarePlan.BarWords(TreatBar.OffDuty)); }
            var w = Weights.Default;
            bool running = offer.Class == WorkClass.Life;
            var hull = p.CurrentHull;
            float walk = ApproachSeconds(bot, hull, p.WorldPosition, running, out bool exact);
            if (hull == null) { return new Appraisal(walk, exact, 0f, default, 0f, 0f); }
            var parts = HazardMap.Appraise(bot, hull.ID, w.WorkCarry, running, false, out string hard);
            return new Appraisal(walk, exact, Risk.Combine(parts), parts, 0f, 0f, 0, hard);
        }

        /// <summary>A SeekCare appraisal (§3.3): the walk to the caregiver holding the bot's Treat lease (Casualty.Partner), else the medbay.</summary>
        private static Appraisal AppraiseSeek(Character bot)
        {
            var partner = Casualty.Partner(bot);
            var to = partner?.CurrentHull ?? Storage.MedicalHull(bot.WorldPosition);
            if (to == null) { return Appraisal.Blocked(CarePlan.NoCareWords); }
            float walk = HullChart.Seconds(bot, to, false, out bool exact);
            if (float.IsInfinity(walk) || float.IsNaN(walk))
            {
                walk = Vector2.Distance(bot.WorldPosition, to.WorldPosition) / HullGraph.DefaultSpeed;
                exact = false;
            }
            return new Appraisal(walk, exact, 0f, default, 0f, 0f);
        }

        /// <summary>In the same clear room, walk to the patient instead of the room's anchor. Keep the chart's hostile cost.</summary>
        internal static float ApproachSeconds(Character bot, Hull hull, Vector2 patient, bool running, out bool exact)
        {
            if (hull != null && bot.CurrentHull == hull && WorldState.Intruders.Count == 0)
            {
                exact = false;
                var delta = patient - bot.WorldPosition;
                float distance = HullGraph.Inside(delta.X, delta.Y);
                if (distance <= HandoffRange) { return 0f; }
                PathCache.Find(bot, hull.ID, running, out _, out float speed);
                return (distance - HandoffRange) / speed;
            }
            float walk = HullChart.Seconds(bot, hull, running, out exact);
            if (float.IsInfinity(walk) || float.IsNaN(walk))
            {
                walk = Vector2.Distance(bot.WorldPosition, patient) / HullGraph.DefaultSpeed;
                exact = false;
            }
            return walk;
        }

        /// <summary>The character a medical key is about (null: gone).</summary>
        private static Character Target(WorkKey key) =>
            key.Target > 0 && key.Target <= ushort.MaxValue ? Entity.FindEntityByID((ushort)key.Target) as Character : null;

        /// <summary>The board Treat lease's presence: the owner spec's (TreatPresent).</summary>
        private static bool TreatBoardPresent(BoardLease lease) => TreatPresent(lease?.Bot, PatientOf(lease));

        /// <summary>A board grant: the bot's rescue loop is bound to the lease (as the owner's Request bound it), then TreatGranted unchanged.</summary>
        private static void TreatBoardGranted(BoardLease lease)
        {
            if (lease?.Bot?.AIController is HumanAIController ai && RescueLoop(ai) is AIObjectiveRescueAll all) { Executor.Bind(lease, all); }
            TreatGranted(lease);
        }

        /// <summary>
        /// A board Treat lease's end (§3.11): one that ran out without the bot showing up passes it over through FailMemory
        /// (Cooldowns.TreatBackOff, 20 s as the owner's table), only when it really didn't come (2.21.1 T: RosterSweep.Penalised).
        /// Noted on BackOffKey (2.22.6 review care-3): the life floor can set it aside, as the owner's floor pass did.
        /// </summary>
        private static void TreatBoardEnded(BoardLease lease, LeaseEnd end, string why)
        {
            if (end != LeaseEnd.Expired || lease?.Bot == null) { return; }
            if (!RosterSweep.Penalised(lease, out string cause))
            {
                Audit.Count(Audit.Mechanism.Treat, $"不退避：{cause}");
                return;
            }
            Audit.Count(Audit.Mechanism.Treat, "退避 20 秒");
            if (PatientOf(lease) is Character p) { FailMemory.Note(lease.Bot, BackOffKey(p), EndCause.TreatBackOff, GameClock.Now); }
        }

        /// <summary>A board SeekCare grant: the wounded bot's seek objective is bound (its presence: the objective alive).</summary>
        private static void SeekGranted(BoardLease lease)
        {
            if (lease?.Bot != null && Casualty.SeekOf(lease.Bot) is AIObjectiveSeekCare seek) { Executor.Bind(lease, seek); }
        }
    }
}
