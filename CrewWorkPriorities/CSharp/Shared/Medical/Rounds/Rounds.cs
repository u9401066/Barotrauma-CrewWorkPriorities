using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 巡房 (ward rounds, 2.20.5). The user asked for the medic to look after the crew on its own initiative: Neurotrauma
    /// shows most of what is serious only on a health scanner, and CWP's medic only went to someone who was a first-aid
    /// patient already, so organ damage nothing aboard treats, an infection or internal bleeding that needs surgery was
    /// named to nobody until it was a crisis. Now, in quiet times (<see cref="Busy"/>), the crew's caregiver (the medic,
    /// or the acting medic) makes a round: everyone aboard our sub it hasn't visited for <see cref="Settings.Every"/>
    /// seconds, nearest first (<see cref="AIObjectiveRounds"/> walks up and looks for <see cref="Settings.Examine"/>
    /// seconds). A look with a charged scanner is an exam like the one made in passing (<see cref="Surgery.ExamineBy"/>:
    /// the beds, the operations and the report then know what only a scanner shows); without one it is a look at what
    /// shows anyway, and the log says so. What is found is said by the diagnosis line (<see cref="MedBrief.Examine"/>);
    /// a healthy crewmate costs no radio line. Anything more urgent interrupts (the objective ranks
    /// <see cref="Priority"/>, and is 0 while the caregiver is busy); the round goes on afterwards with who is left.
    /// A medical job of its own holds the round (<see cref="OwnJob"/>: it ranks below and was walked away from), a standby only for the
    /// first <see cref="Settings.Interval"/> seconds (<see cref="StandbyHolds"/>), and a scanner without a charge is
    /// given <see cref="ScannerGrace"/> seconds to be recharged first.
    /// The round keeps its own time of each visit: the exams made in passing renew twice a second for whoever works
    /// next to the medic, so by them alone that crewmate would never be visited and its findings never said.
    /// </summary>
    internal static partial class Rounds
    {
        internal static Module Register() => new Module("巡房") { Tick = (m, c) => Update(), Reset = Reset, Sections = new[] { new SettingsSection("Rounds", Settings.Load) } };

        /// <summary>&lt;Rounds&gt;: the caregiver's rounds in quiet times.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Seconds between the starts of two rounds, at least (and from the start of the game round to the first).</summary>
            public static float Interval = 300f;
            /// <summary>A crewmate is visited again this long after its last visit.</summary>
            public static float Every = 600f;
            /// <summary>Seconds the caregiver looks at each.</summary>
            public static float Examine = 3f;
            /// <summary>Players are visited too (false: bots only).</summary>
            public static bool Players = true;
            /// <summary>2.20.7: the passengers and the dwellers the crew treats are visited too, after the sub's crew (false: the crew only).</summary>
            public static bool Passengers = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Interval = r.Float("interval", 300f, 30f, 3600f);
                Every = r.Float("every", 600f, 60f, 7200f);
                Examine = r.Float("examine", 3f, 1f, 30f);
                Players = r.Bool("players", true);
                Passengers = r.Bool("passengers", true);
            }
        }

        /// <summary>
        /// Below the medic's standby (44), the quiet first aid (45), battle stations, the watch, fires, leaks and the
        /// medicine restock (52 to 57); above ordinary tidying (20), the floor sweep (35), crafting (25, 30), blood typing (22),
        /// the scanner's chores (21) and idling.
        /// </summary>
        internal const float Priority = MedBrief.StandbyPriority - 1f;
        private const double StepEvery = 1.0;
        /// <summary>A player hears about its own visit at most this often (seconds).</summary>
        private const float PlayerLineEvery = 600f;

        /// <summary>One round: who is still to be seen, what came of the others, and the visit under way.</summary>
        private sealed class Round
        {
            public Character Medic;
            public readonly List<Character> Due = new List<Character>();
            public readonly List<(string Name, string Finding, bool Scanned, bool News)> Seen = new List<(string, string, bool, bool)>();
            public readonly List<(string Name, string Why)> Missed = new List<(string, string)>();
            public Character Target;
            /// <summary>Seconds spent on the current target so far (the walk and the look), and of them looking at it.</summary>
            public double Spent;
            public float Looked;
            public double Started, LastWorked;
            /// <summary>2.21: its Errand lease expired (the caregiver hasn't been at it for the class's limit): closed like an overdue round.</summary>
            public bool Lapsed;
        }

        private static Round round;
        /// <summary>When the round last looked at each crewmate, and whether that was an exam with a scanner.</summary>
        private static readonly Dictionary<Character, (double At, bool Scanned)> visited = new Dictionary<Character, (double, bool)>();
        /// <summary>Not visited again before then (the caregiver couldn't get to them), and how often in a row that happened.</summary>
        private static readonly Dictionary<Character, double> retry = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, int> misses = new Dictionary<Character, int>();
        /// <summary>Since when a chore has been in its hands, and since when the scanner it carries has had no charge (NaN: not so).</summary>
        private static double lastStart, lastStep, nextStep, choreSince = double.NaN, flatSince = double.NaN;
        /// <summary>Why the caregiver has no time now (null: it has), as of the last step.</summary>
        private static string busy;
        private static int rounds, visits, found;
        /// <summary>
        /// The test harness: no rounds while another scenario runs (a round would take the medic away from the blood test
        /// or the scanner chore that scenario times). Cleared with every new game round.
        /// </summary>
        internal static bool TestOff;
        /// <summary>How the last round ended (the console line), for cwp_status.</summary>
        private static string lastClosing;

        public static void Reset()
        {
            round = null;
            visited.Clear();
            retry.Clear();
            misses.Clear();
            // The first round comes an interval into the game round: the caregiver gets its gear (the scanner) first.
            lastStart = lastStep = Timing.TotalTime;
            nextStep = 0.0;
            choreSince = flatSince = double.NaN;
            busy = null;
            TestOff = false;
            lastClosing = null;
            rounds = visits = found = 0;
            ResetBoard();
        }

        /// <summary>From the per-bot tick; steps once a second for the whole crew.</summary>
        public static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextStep) { return; }
            nextStep = now + StepEvery;
            double elapsed = Math.Min(now - lastStep, 2.0 * StepEvery);
            lastStep = now;
            try { Step(now, elapsed); }
            catch (Exception e) { ModLog.Error("Rounds.Update", e); }
        }

        private static void Step(double now, double elapsed)
        {
            if (!Settings.Enabled || TestOff || Submarine.MainSub == null)
            {
                round = null;
                busy = null;
                return;
            }
            WorldState.Refresh();
            // 2.22.6 (rescueboard): the work board grants the round (Rounds.Board.cs); here only its own caregiver goes on with it.
            bool board = OnBoard;
            var medic = round != null && Config.IsManagedBot(round.Medic) && WorldState.IsCaregiver(round.Medic) ? round.Medic : board ? null : Caregiver();
            if (medic?.AIController is not HumanAIController ai)
            {
                if (board)
                {
                    busy = round == null ? ShipUnrest() : "醫官不能繼續";
                    if (round != null) { CloseForBoard(busy); }
                    return;
                }
                busy = "沒有能巡房的醫官";
                if (round != null && Overdue(now - round.LastWorked, now - round.Started)) { Close(busy); }
                return;
            }
            if (round != null && round.Medic != medic)
            {
                Log.Detail(LogArea.Medical, $"[CWP 巡房] {round.Medic?.Name} 不能繼續，{medic.Name} 接著巡（還有 {round.Due.Count} 人）", Color.LightBlue);
                round.Medic = medic;
                round.Target = null;
                Claim(round, medic);
            }
            var manager = ai.ObjectiveManager;
            // 2.22.6 (P7): the ship's part of the test is the ship mode's calm (the old flags with shipmode off: ShipUnrest).
            busy = ShipUnrest() ?? Busy(false, false, false, false, Unfit(medic), Ordered(manager), FirstAidPatients(manager),
                OwnJob(medic, manager), StandbyHolds(MedBrief.StandbyFor(medic), Settings.Interval));
            if (round == null)
            {
                if (!board) { TryStart(medic, manager, now); }
                return;
            }
            bool working = busy == null && manager.CurrentObjective is AIObjectiveRounds;
            if (busy == null)
            {
                if (round.Target == null || !Counts(round.Target, medic)) { NextTarget(round, now); }
                if (round == null) { return; }
                if (!board && !manager.Objectives.Any(o => o is AIObjectiveRounds)) { manager.AddObjective(new AIObjectiveRounds(medic, manager)); }
            }
            if (working)
            {
                round.LastWorked = now;
                round.Spent += elapsed;
                if (GivesUp(round.Spent, Settings.Examine)) { Miss(round.Target, "一直沒追上", now); }
            }
            if (round != null && (Overdue(now - round.LastWorked, now - round.Started) || round.Lapsed))
            {
                Close(busy ?? (working ? "巡太久了" : $"醫官在忙別的：{Executor.Trips.Describe(manager.CurrentObjective)}"));
            }
        }

        /// <summary>2.21: the round as the caregiver's Errand lease, present while its round objective is what it does.</summary>
        private static void Claim(Round r, Character medic)
        {
            var m = (medic.AIController as HumanAIController)?.ObjectiveManager;
            // R23 legacy rescueboard
            RosterSweep.Claim(medic, ErrandSource.WardRound, medic.ID, "巡房", "Rounds", WorkClass.Upkeep, null, null,
                held: () => round == r && r.Medic == medic, lapse: () => r.Lapsed = true, working: () => m?.CurrentObjective is AIObjectiveRounds);
        }

        private static void TryStart(Character medic, AIObjectiveManager manager, double now)
        {
            // Asked every second, not only once a round is due: a scanner that has long been flat costs the round no wait.
            bool flat = HealthScanner.Carried(medic) != null && !HealthScanner.Usable(medic);
            flatSince = !flat ? double.NaN : double.IsNaN(flatSince) ? now : flatSince;
            if (busy != null || now - lastStart < Settings.Interval)
            {
                choreSince = double.NaN;
                return;
            }
            var current = manager.CurrentObjective;
            // Something more important than a round is its job right now (a repair, restocking medicine). Not its standby:
            // when that no longer holds the round back (StandbyHolds), it steps aside for it. 2.21: through the roster (the
            // orders, the caregiver's fitness and its place are Busy's, above); a round walks to everyone: far for a tethered bot.
            bool legacy = !(current != null && current is not AIObjectiveIdle && current is not AIObjectiveStandBy && current.Priority >= Priority);
            var need = FreeNeed.Legacy(Priority, FreeClaims.None, FreeFlags.Far | FreeFlags.MainSub | FreeFlags.IdleLikeIsFree | FreeFlags.AllowOrdered);
            if (!RosterSweep.Free(medic, need, "Rounds.TryStart", legacy)) { return; }
            bool midChore = current is AIObjectiveLoadItems || current is AIObjectiveCleanupItems || current is AIObjectiveCleanupItem;
            if (!midChore) { choreSince = double.NaN; }
            else if (double.IsNaN(choreSince)) { choreSince = now; }
            var due = DueList(medic, now);
            if (!MayStart(true, now - lastStart, Settings.Interval, due.Count, midChore, midChore ? now - choreSince : 0.0, flat, flat ? now - flatSince : 0.0)) { return; }
            choreSince = double.NaN;
            lastStart = now;
            rounds++;
            round = new Round { Medic = medic, Started = now, LastWorked = now };
            round.Due.AddRange(due);
            bool scans = MedicalKnowledge.HasScanner(medic);
            Log.Line($"[CWP 巡房] {medic.Name} 開始巡房：要看 {due.Count} 人（{string.Join("、", due.Take(8).Select(c => c.Name))}{(due.Count > 8 ? "…" : "")}）" +
                (scans ? "，帶著能用的健康掃描器" : "，沒有能用的健康掃描器，只看外表看得出來的"), Color.LightBlue);
            NextTarget(round, now);
            if (round == null) { return; }
            manager.AddObjective(new AIObjectiveRounds(medic, manager));
            Claim(round, medic);
        }

        /// <summary>
        /// Who makes the rounds: a managed caregiver at home who can work (aboard, or in our station while it is home), one
        /// aboard first, then one with a working scanner, then a real medic.
        /// </summary>
        private static Character Caregiver() =>
            WorldState.caregivers.Where(c => Config.IsManagedBot(c) && c.CurrentHull != null && HomeScope.IsHome(c.Submarine))
                .OrderByDescending(c => WorldState.IsCrewSub(c.Submarine)).ThenByDescending(MedicalKnowledge.HasScanner).ThenByDescending(c => c.IsMedic).ThenBy(c => c.ID).FirstOrDefault();

        /// <summary>
        /// A medical job of its own under way: making medicine (salvaging, a batch, taking it out of a machine), drawing
        /// or typing blood. All rank below the round, which walked the medic away from them half done; each has its own
        /// time limit, so the round never waits for ever.
        /// </summary>
        private static bool OwnJob(Character medic, AIObjectiveManager manager) =>
            MedicalCrafting.Holds(medic) || manager.CurrentObjective is AIObjectiveDrawBlood || manager.CurrentObjective is AIObjectiveBloodTest;

        /// <summary>Not up to a round itself: can't act, not at home (our sub, or our station while it is home), badly hurt (Casualty) or off duty by its own signs.</summary>
        private static bool Unfit(Character medic) =>
            !WorldState.IsAvailable(medic) || medic.CurrentHull == null || !HomeScope.IsHome(medic.Submarine) || Casualty.IsWounded(medic) || Triage.OffDuty(medic);

        /// <summary>A player's order other than first aid (that one is 0 with nobody to treat, and outranks the round with someone).</summary>
        private static bool Ordered(AIObjectiveManager manager) =>
            manager.ForcedOrder != null || manager.CurrentOrders.Any(o => o.Objective is not AIObjectiveRescueAll);

        /// <summary>The patients its first aid has now (as an autonomous job or as an order): those it could give something to (RescueGate).</summary>
        private static int FirstAidPatients(AIObjectiveManager manager)
        {
            int n = 0;
            foreach (var o in manager.Objectives) { if (o is AIObjectiveRescueAll all && all.Priority > 0f) { n += all.Targets.Count; } }
            foreach (var order in manager.CurrentOrders) { if (order.Objective is AIObjectiveRescueAll all && all.Priority > 0f) { n += all.Targets.Count; } }
            return n;
        }

        /// <summary>
        /// Someone the round looks at (<see cref="Visits"/>): one of the crew, and (2.20.7, &lt;Rounds passengers&gt;) a passenger
        /// or a dweller the crew treats (<see cref="Patients.Routine"/>: in play a mission patient got worse for minutes
        /// and was first looked at when she fell).
        /// </summary>
        private static bool Counts(Character c, Character medic) =>
            c != null && !c.Removed && c.IsHuman && c.CharacterHealth != null &&
            Visits(c == medic, !c.IsDead, Patients.IsCrew(c) || (Settings.Passengers && Patients.Routine(c)), HomeScope.IsAtHome(c), Triage.Held(c), Patients.IsPlayerPatient(c), Settings.Players);

        /// <summary>
        /// Everyone due for a visit by this caregiver now (<see cref="Due"/>), leaving out who it couldn't get to lately and
        /// who stands where something aboard irradiates (Hazards: a round is no reason to go in there).
        /// </summary>
        private static List<Character> DueList(Character medic, double now)
        {
            bool scans = MedicalKnowledge.HasScanner(medic);
            var list = new List<Character>();
            foreach (var c in Character.CharacterList)
            {
                if (!Counts(c, medic) || (retry.TryGetValue(c, out double until) && now < until) || Hazards.KeepsOut(medic, c.WorldPosition, c.CurrentHull)) { continue; }
                bool known = visited.TryGetValue(c, out var last);
                if (Due(known ? now - last.At : double.PositiveInfinity, known && last.Scanned, scans, Settings.Every)) { list.Add(c); }
            }
            if (visited.Count > 128) { foreach (var gone in visited.Keys.Where(c => c.Removed || c.IsDead).ToList()) { visited.Remove(gone); } }
            if (misses.Count > 64) { foreach (var gone in misses.Keys.Where(c => c.Removed || c.IsDead).ToList()) { misses.Remove(gone); } }
            if (retry.Count > 64) { foreach (var over in retry.Where(p => now >= p.Value).Select(p => p.Key).ToList()) { retry.Remove(over); } }
            return list;
        }

        /// <summary>cwp_status: rounds made, what the caregiver is doing about them now.</summary>
        public static string Summary()
        {
            if (!Settings.Enabled || TestOff) { return TestOff ? "巡房：關閉（測試中的其他情境）" : "巡房：關閉"; }
            double now = Timing.TotalTime;
            string state = round != null
                ? (busy != null ? $"暫停（{busy}）" : $"{round.Medic?.Name} 巡房中{(round.Target != null ? $" → {round.Target.Name}" : "")}") + $"，還有 {round.Due.Count} 人"
                : busy != null ? $"現在不巡（{busy}）"
                : now - lastStart < Settings.Interval ? $"下一輪最快 {Settings.Interval - (now - lastStart):0} 秒後" : "等有人到期";
            return $"巡房：{rounds} 輪、看了 {visits} 人次、有狀況 {found} 人次（每 {Settings.Every:0} 秒看一次，兩輪至少隔 {Settings.Interval:0} 秒，每人看 {Settings.Examine:0} 秒" +
                $"{(Settings.Players ? "" : "，不看玩家")}）｜{state}{(lastClosing != null ? $"｜上一輪：{lastClosing}" : "")}";
        }
    }
}
