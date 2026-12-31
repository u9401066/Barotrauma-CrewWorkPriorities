// 2.22.6 K4 (SPEC-2.22.6 §3.5, C6, D-6.12): the blood bank's draws on the work board. The bank's ten-second decision (Decide:
// the donor rules, the windows, the emergency order) is unchanged; on the board it ends in a wanted draw or test instead of
// starting one with the medic it picked (PickDrawer only asks whether some medic could). This publishes that one job (Sub
// ErrandSource.BloodBank 4, Target the donor): the stock's draw a Rest job of Weights.BloodDrawPoints (20), only in the ship
// mode's Calm; a patient's draw or test a Life-class job with the crisis craft's stake (CareStakes.Craft: the blood is half of
// saving the life, APPROX A47) when the patient's plan gives a clock, else Rest points of a life. D-6.12 ("never in a
// crisis") is kept for the donor's sake as: no draw while boarded, flooding or abandoning; in a fight or while an enemy vessel is
// open (2.22.6 review rescue-7: ShipMode.Crisis's other part) only for a patient with a clock, from somebody without a post (2.26.2;
// before, none at all); the patient's own dead letter (the third part) does not stop the draw that would end it. The appraisal
// is WhyNotDrawer, an empty pack within reach (a draw), the donor approachable, the walk; the grant starts the old objective.
// 2.22.9 (D1): the old pick's RosterSweep.Claim is deleted with <CareFixes rescueboard>; with the board's jobs off the bank
// decides nothing (vanilla).
using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>The blood bank's draws on the board (2.22.6 §3.5, C6).</summary>
    internal static partial class BloodBank
    {
        /// <summary>The bank's draws run on the board: the board's jobs on (2.22.9 D1: else the bank stays vanilla).</summary>
        internal static bool OnBoard => BoardJobs.On;

        /// <summary>A wanted draw or test is offered this long after the decision that made it (the next decision makes it again).</summary>
        private const double WantFor = 12.0;

        /// <summary>A draw or test the bank's decision wants on the board.</summary>
        private sealed class Wanted
        {
            /// <summary>A blood test (else a draw).</summary>
            public bool Test;
            /// <summary>Whom it draws from or tests, the type drawn, the patient it is for (null: the stock).</summary>
            public Character Donor, Patient;
            /// <summary>The donor's known type (a draw).</summary>
            public string Type;
            /// <summary>The donor is a passenger.</summary>
            public bool Passenger;
            /// <summary>The objective's priority (the stock's 22, a patient's the top of automatic work).</summary>
            public float Priority;
            /// <summary>When it was decided.</summary>
            public double At;
            /// <summary>The log's reason and the line to the donor (null: none).</summary>
            public string Why, Line;
        }

        /// <summary>The draw or test wanted now (null: none).</summary>
        private static ref Wanted want => ref Mine.want;

        /// <summary>
        /// Why no blood is drawn for this patient now (null: nothing against it): boarded, flooding or abandoning; in a fight or by
        /// an enemy vessel only for one with a clock (2.26.2: it was for nobody, so who bled out in a long fight got no blood though a
        /// donor stood by; 2.18.0 promised it). Whoever holds a post or saves a life then doesn't give (<see cref="AtPost"/>).
        /// </summary>
        private static string Barred(Character patient) =>
            WorldState.Boarded ? "正被登艦"
            : HardMode() && (ShipMode.Mode is ShipModeState.Flooding or ShipModeState.Abandon || float.IsInfinity(CarePlan.ClockOf(patient)))
                ? $"船在{HardWords()}（捐血的人會變成第二個傷患）" : null;

        /// <summary>
        /// In a hard mode: at a gun, the helm, a breach, a fire, a boarder or somebody's life (waiting for damage is no post), or under
        /// a player's order (which has no lease).
        /// </summary>
        internal static bool AtPost(Character d) =>
            HardMode() && ((Leases.Of(d) is BoardLease held && held.Class <= WorkClass.Station && held.Kind != WorkKind.Standby) ||
                (d.AIController is HumanAIController ai && Roster.Ordered(ai.ObjectiveManager)));

        /// <summary>
        /// ShipMode.Crisis without the dead letters (a hard mode, Combat, Flooding, Abandon, or an enemy vessel open) while the
        /// ship mode is live: the donor may become a second casualty (D-6.12).
        /// </summary>
        private static bool HardMode() => OnBoard && ShipMode.Live && (ShipMode.Mode is ShipModeState.Combat or ShipModeState.Flooding or ShipModeState.Abandon || ShipMode.EnemyOpen);

        /// <summary>The hard mode in words (the decision's wait line).</summary>
        private static string HardWords() => ShipMode.Mode switch
        {
            ShipModeState.Combat => "戰鬥中",
            ShipModeState.Flooding => "進水中",
            ShipModeState.Abandon => "棄船中",
            _ => "有敵船的狀況中",
        };

        /// <summary>The decision wants this draw or test on the board.</summary>
        private static void Want(bool test, Character donor, string type, Character patient, bool passenger, float priority, double now, string why, string line)
        {
            want = new Wanted { Test = test, Donor = donor, Type = type, Patient = patient, Passenger = passenger, Priority = priority, At = now, Why = why, Line = line };
            lastWhy = null;
            Log.Detail(LogArea.Medical, $"[CWP 血庫] {why} → 工作板派人{(test ? "驗血型" : "抽血")}（{donor.Name}）", Color.LightBlue);
        }

        /// <summary>Once a second from the board jobs' sources: the wanted draw or test while nobody is on one and its gate holds.</summary>
        internal static void Publish(double now)
        {
            var w = want;
            if (!OnBoard || w == null || job != null || !Active) { return; }
            bool emergency = w.Patient != null;
            if (now - w.At > WantFor || w.Donor.Removed || w.Donor.IsDead || (emergency && (w.Patient.Removed || w.Patient.IsDead)) ||
                (emergency ? Barred(w.Patient) != null : ShipMode.Live && !ShipMode.Calm))
            {
                want = null;
                return;
            }
            var key = new WorkKey(WorkKind.Job, w.Donor.ID, (int)ErrandSource.BloodBank);
            string label = $"血庫：{(w.Test ? "驗" : "抽")} {w.Donor.Name}{(emergency ? $"（給 {w.Patient.Name}）" : "")}";
            WorkOffer offer;
            if (!emergency)
            {
                float points = Weights.Default.BloodDrawPoints;
                offer = new WorkOffer(key, label, "BloodBank", points, siteHull: w.Donor.CurrentHull?.ID ?? 0, cls: WorkClass.Support, ttl: 3f,
                    stake: new Stake(Layer.Rest, 0f, 0f, Weights.Default.DefaultWork, points: points));
            }
            else
            {
                var stake = CareStakes.Craft(CarePlan.LifeOf(w.Patient), CarePlan.ClockOf(w.Patient), Weights.Default, out float clock);
                float value = LeaseRules.ClassValue(WorkClass.Life);
                if (stake.Layer != Layer.Life || float.IsInfinity(clock) || float.IsNaN(clock))
                {
                    stake = new Stake(Layer.Rest, 0f, 0f, Weights.Default.DefaultWork, points: value);
                    clock = float.PositiveInfinity;
                }
                offer = new WorkOffer(key, label, "BloodBank", value, clock: clock, siteHull: w.Donor.CurrentHull?.ID ?? 0, cls: WorkClass.Life, ttl: 3f, stake: stake);
            }
            BoardJobs.Publish(new BoardJob
            {
                Offer = offer,
                Appraise = (bot, o) => Appraise(bot, w),
                Act = lease => Act(lease, w),
                Wanted = () => OnBoard && (job != null ? job.Lease != null && job.Lease.Key.Equals(key) : want == w),
                Ended = Ended,
                Group = "血庫",
            });
        }

        /// <summary>
        /// One medic's cell: able to draw (<see cref="WhyNotDrawer"/>), not the donor, an empty pack within reach (a draw), the
        /// donor approachable from where it is; seconds: the running walk to the donor and a draw's work.
        /// </summary>
        private static Appraisal Appraise(Character bot, Wanted w)
        {
            if (WhyNotDrawer(bot) is string why) { return Appraisal.Blocked(why); }
            if (bot == w.Donor) { return Appraisal.Blocked("不能抽自己"); }
            if (!BloodTypes.CanGet(bot, w.Test ? BloodTypes.Analyser : EmptyPack)) { return Appraisal.Blocked(w.Test ? "拿不到能用的血液分析儀" : "拿不到空血袋"); }
            if (!Approachable(bot, w.Donor)) { return Appraisal.Blocked(Unsafe(w.Donor)); }
            float seconds = HullChart.Seconds(bot, w.Donor.CurrentHull, running: true, out bool exact);
            if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { return Appraisal.Blocked("走不到"); }
            return new Appraisal(seconds + Weights.Default.DefaultWork, exact, 0f, default, 0f, 0f);
        }

        /// <summary>The grant: the old start (draw or test) with the granted medic, its job carrying the lease.</summary>
        private static Actuation Act(BoardLease lease, Wanted w)
        {
            var medic = lease.Bot;
            double now = GameClock.Now;
            if (!OnBoard || job != null || want != w || medic?.AIController is not HumanAIController ai) { return null; }
            if (WhyNotDrawer(medic) != null || medic == w.Donor || !Approachable(medic, w.Donor) || (w.Test && BloodTypes.TestRunning)) { return null; }
            if (!BloodTypes.CanGet(medic, w.Test ? BloodTypes.Analyser : EmptyPack)) { return null; }
            want = null;
            if (w.Test) { BeginTest(medic, ai, w.Donor, w.Patient, w.Priority, now, w.Why); }
            else { Begin(medic, ai, w.Donor, w.Type, w.Patient, w.Passenger, w.Priority, now, w.Why, w.Line); }
            var j = job;
            if (j == null) { return null; }
            j.Lease = lease;
            var objective = (AIObjective)j.Draw ?? j.Test;
            return new Actuation { Make = (l, m) => objective, StallAfter = (float)Timeout };
        }

        /// <summary>The test starts (from the board's grant): the objective, the job, the log.</summary>
        private static void BeginTest(Character medic, HumanAIController ai, Character target, Character patient, float priority, double now, string why)
        {
            var objective = new AIObjectiveBloodTest(medic, ai.ObjectiveManager, target, priority, ErrandSource.BloodBank);
            // V1 grant: the test the board granted (BeginTest from the bank job's Act)
            ai.ObjectiveManager.AddObjective(objective);
            job = new Job { Medic = medic, Donor = target, Patient = patient, Test = objective, Started = now, What = $"驗 {target.Name} 的血型" };
            lastWhy = null;
            Log.Detail(LogArea.Medical, $"[CWP 血庫] {why} → {medic.Name} 先驗血型", Color.LightBlue);
        }

        /// <summary>The job ended in Follow: its board lease ends with it.</summary>
        private static void EndLease(Job j, string why)
        {
            if (j.Lease != null && j.Lease.Live) { Leases.Release(j.Lease, LeaseEnd.Released, why); }
        }

        /// <summary>
        /// A bank lease ended. Done or failed by its objective: Follow settles the job as before (verified, or failed with its
        /// reason). Taken by the board (no longer calm, a hard mode, preempted, an order): put down, not a failure; the next
        /// decision comes within a second.
        /// </summary>
        private static void Ended(BoardLease lease, LeaseEnd end, string why)
        {
            var j = job;
            if (j == null || j.Lease != lease) { return; }
            var objective = (AIObjective)j.Draw ?? j.Test;
            if (objective.IsCompleted || (j.Draw != null && j.Draw.DrawnAt >= 0.0) || lease.EndCause is EndCause.Failed or EndCause.Unreachable or EndCause.Stalled or EndCause.NoShow) { return; }
            job = null;
            nextUpdate = System.Math.Min(nextUpdate, GameClock.Now + 1.0);
            Log.Detail(LogArea.Medical, $"[CWP 血庫] {j.Medic.Name} 先放下「{j.What}」：工作板收回（{why}）", Color.LightBlue);
        }
    }
}
