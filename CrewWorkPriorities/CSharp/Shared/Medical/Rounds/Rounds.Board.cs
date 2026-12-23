// 2.22.6 K3 (SPEC-2.22.6 §3.5, §4.3, P7; contract C0). With the board's jobs on, the ward round is
// one Rest BoardJob (Sub = ErrandSource.WardRound 26, Target = the main sub; Upkeep class, 10 points: the default stake of its
// class) published only while the ship is calm (ShipUnrest: ShipMode.Calm; the old flags with <MachineFixes shipmode> off,
// through the App's hook), the interval since the last round is over and (2.26.0) someone is due. The 2.22.5 caregiver rules are
// the appraisal (a caregiver of ours at home, fit, no player order, no patient it could treat, no medical job of its own, no fresh standby,
// MayStart's chore and scanner graces, someone due) and its preference order is seconds (aboard the sub, a working scanner, a
// real medic: APPROX A57). The grant starts the round with the lease's bot; the existing AIObjectiveRounds is made by the
// actuator; the round's own step goes on with it (Rounds.Step) and its close ends the lease. 2.22.9 (D1): the 2.22.5 own pick
// (Caregiver, TryStart) and its RosterSweep claim are deleted with rescueboard. Wiring (C0, integrator): App/BoardKinds.MedicalJobs.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The ward round on the board (2.22.6 §3.5, C6, P7).</summary>
    internal static partial class Rounds
    {
        /// <summary>The report group of the round's job.</summary>
        private const string RoundGroup = "巡房";
        /// <summary>The preference order as seconds (APPROX A57): not aboard the sub, no working scanner, not a real medic.</summary>
        private const float AwaySeconds = 30f, NoScannerSeconds = 20f, NotMedicSeconds = 10f;

        /// <summary>
        /// The App's answer for the ship part of the busy test (null: calm): ShipMode.Calm while the ship mode is live, the old
        /// flags otherwise (App/ShipSignalSource, where lint R29 keeps them). True: for a round under way, which carries on in an
        /// alert (2.26.0). Unset: the ship mode's own calm.
        /// </summary>
        internal static Func<bool, string> Unrest;

        /// <summary>The round goes through the board: the board's jobs on (2.22.9, D1: off or isolated, no CWP round: vanilla).</summary>
        private static bool OnBoard => BoardJobs.On;

        /// <summary>The round's job (built once).</summary>
        private static ref BoardJob roundJob => ref Mine.roundJob;
        /// <summary>The live grant of the current round (null: none).</summary>
        private static ref BoardLease roundLease => ref Mine.roundLease;
        /// <summary>Per caregiver: since when its scanner has had no charge, and since when it has had a chore in its hands.</summary>
        private static Dictionary<Character, double> flatAt => Mine.flatAt;
        private static Dictionary<Character, double> choreAt => Mine.choreAt;
        /// <summary>Per caregiver: how many are due for its round, read at most once a second.</summary>
        private static Dictionary<Character, (double At, int Count)> dueCount => Mine.dueCount;

        /// <summary>The ship part of the busy test: null when calm (P7) or, with &lt;Rounds alert&gt; and a round under way, when nothing worse than an alert is on; else why not.</summary>
        private static string ShipUnrest() => Unrest != null ? Unrest(Settings.Alert && round != null) : ShipMode.Calm ? null : "船上不平靜";

        /// <summary>Once a second from the board jobs' sources: the round's job while one may start, or while the granted one runs.</summary>
        internal static void Publish(double now)
        {
            if (!OnBoard || !Config.Enabled || !Config.IsAuthority || !Settings.Enabled || TestOff || Submarine.MainSub == null) { return; }
            if (round != null)
            {
                if (roundLease != null && roundLease.Live) { PublishJob(); }
                return;
            }
            if (ShipUnrest() != null || now - lastStart < Settings.Interval || !AnyDue(now)) { return; }
            PublishJob();
        }

        /// <summary>
        /// 2.26.0: someone is due for a caregiver of ours at home (one who is busy counts too: then it really is work left lying).
        /// Play 12-23 offered a round with nobody due for five minutes: "nobody does it", and in the end the medic, who alone can,
        /// joked that nobody wanted it.
        /// </summary>
        private static bool AnyDue(double now)
        {
            foreach (var c in Character.CharacterList)
            {
                if (Config.IsManagedBot(c) && !c.IsDead && WorldState.IsCaregiver(c) && HomeScope.IsHome(c.Submarine) && DueCount(c, now) > 0) { return true; }
            }
            return false;
        }

        /// <summary>The round's offer this second (Upkeep, 10 points: Rest by its class's default stake; far work: it walks everywhere).</summary>
        private static void PublishJob()
        {
            roundJob ??= new BoardJob
            {
                Appraise = (bot, offer) => Appraise(bot),
                Act = Act,
                Wanted = () => OnBoard && Settings.Enabled && !TestOff && (round != null ? roundLease != null && roundLease.Live : ShipUnrest() == null),
                Ended = (lease, end, why) => Ended(lease, why),
                Group = RoundGroup,
            };
            var key = new WorkKey(WorkKind.Job, Submarine.MainSub.ID, (int)ErrandSource.WardRound);
            roundJob.Offer = new WorkOffer(key, "巡房", "Rounds", LeaseRules.ClassValue(WorkClass.Upkeep), cls: WorkClass.Upkeep, needs: WorkNeeds.Far | WorkNeeds.Caregiver, ttl: 3f);
            BoardJobs.Publish(roundJob);
        }

        /// <summary>The 2.22.5 caregiver rules for one bot as blocks; its preference order as seconds.</summary>
        private static Appraisal Appraise(Character bot)
        {
            string why = Unready(bot, GameClock.Now);
            if (why != null) { return Appraisal.Blocked(why); }
            float seconds = (WorldState.IsCrewSub(bot.Submarine) ? 0f : AwaySeconds) + (MedicalKnowledge.HasScanner(bot) ? 0f : NoScannerSeconds) + (bot.IsMedic ? 0f : NotMedicSeconds);
            return new Appraisal(seconds, false, 0f, default, 0f, 0f);
        }

        /// <summary>Why this bot can't start the round now (null: it can): Caregiver's, Busy's and MayStart's rules for it.</summary>
        private static string Unready(Character bot, double now)
        {
            if (round != null && round.Medic != bot) { return "已經有人在巡房"; }
            if (bot == null || !Config.IsManagedBot(bot) || !WorldState.IsCaregiver(bot) || bot.AIController is not HumanAIController ai) { return "不是醫官"; }
            if (bot.CurrentHull == null || !HomeScope.IsHome(bot.Submarine)) { return "不在船上"; }
            var manager = ai.ObjectiveManager;
            if (Busy(false, false, false, false, Unfit(bot), Ordered(manager), FirstAidPatients(manager), OwnJob(bot, manager),
                StandbyHolds(MedBrief.StandbyFor(bot), Settings.Interval)) is string busyNow) { return busyNow; }
            if (round != null) { return null; }
            var current = manager.CurrentObjective;
            bool flat = HealthScanner.Carried(bot) != null && !HealthScanner.Usable(bot);
            double flatFor = Since(flatAt, bot, flat, now);
            bool midChore = current is AIObjectiveLoadItems || current is AIObjectiveCleanupItems || current is AIObjectiveCleanupItem;
            double choreFor = Since(choreAt, bot, midChore, now);
            if (!MayStart(true, now - lastStart, Settings.Interval, DueCount(bot, now), midChore, choreFor, flat, flatFor))
            {
                return DueCount(bot, now) == 0 ? "沒人到期" : midChore ? "手上的雜事先做完" : flat ? "掃描器沒電，先充電" : "還沒到下一輪";
            }
            return null;
        }

        /// <summary>How long <paramref name="on"/> has held for this bot (0 when it doesn't now; the table keeps when it started).</summary>
        private static double Since(Dictionary<Character, double> table, Character bot, bool on, double now)
        {
            if (!on)
            {
                table.Remove(bot);
                return 0.0;
            }
            if (!table.TryGetValue(bot, out double at)) { table[bot] = at = now; }
            return now - at;
        }

        /// <summary>How many are due for this caregiver's round (DueList), read at most once a second.</summary>
        private static int DueCount(Character bot, double now)
        {
            if (dueCount.TryGetValue(bot, out var d) && now - d.At < 1.0) { return d.Count; }
            if (dueCount.Count > 32) { dueCount.Clear(); }
            int n = DueList(bot, now).Count;
            dueCount[bot] = (now, n);
            return n;
        }

        /// <summary>The grant: the round starts with the lease's bot (TryStart's start), the actuator makes AIObjectiveRounds; done when it closes.</summary>
        private static Actuation Act(BoardLease lease)
        {
            var medic = lease?.Bot;
            double now = GameClock.Now;
            if (round != null || medic?.AIController is not HumanAIController || !OnBoard) { return null; }
            var due = DueList(medic, now);
            if (due.Count == 0) { return null; }
            lastStart = now;
            rounds++;
            var r = new Round { Medic = medic, Started = now, LastWorked = now };
            round = r;
            r.Due.AddRange(due);
            bool scans = MedicalKnowledge.HasScanner(medic);
            Log.Key(LogArea.Medical, $"[CWP 巡房] {medic.Name} 開始巡房：要看 {due.Count} 人（{string.Join("、", due.Take(8).Select(c => c.Name))}{(due.Count > 8 ? "…" : "")}）" +
                (scans ? "，帶著能用的健康掃描器" : "，沒有能用的健康掃描器，只看外表看得出來的") + "（工作板）", Color.LightBlue);
            NextTarget(r, now);
            if (round != r) { return null; }
            roundLease = lease;
            flatAt.Remove(medic);
            choreAt.Remove(medic);
            return new Actuation
            {
                Make = (l, manager) => new AIObjectiveRounds(l.Bot, manager),
                Done = l => round != r,
            };
        }

        /// <summary>
        /// The round's grant ended: a round still under way with that caregiver closes (who is left stays due). 2.22.6 recheck 5
        /// (r5b-1): vanilla clearing the caregiver's objectives (CreateAutonomousObjectives: its retry after a failed autonomous
        /// objective, the last order dismissed; ds 85756, 87575) with no player order is not the caregiver's failure: the failure
        /// memory the actuator just wrote is forgotten and the next round may start at once (who is left is due again). A medic
        /// knocked down is not this case (recheck 6, rounds-2; recheck 7, rounds7-2): the sweep usually ends the lease as Unfit
        /// first, but with the slicer vanilla's reset on the hit can reach the watch before the next sweep, so a medic that is
        /// not able closes the round as called away ("倒下了") here too.
        /// </summary>
        private static void Ended(BoardLease lease, string why)
        {
            if (lease == null || lease != roundLease) { return; }
            roundLease = null;
            if (round == null || round.Medic != lease.Bot) { return; }
            var bot = lease.Bot;
            bool removed = string.Equals(why, Actuator.RemovedWhy, StringComparison.Ordinal);
            if (removed && !WorldState.IsAble(bot))
            {
                Close("醫官被叫走了：倒下了");
                return;
            }
            if (removed && bot?.AIController is HumanAIController ai && !Ordered(ai.ObjectiveManager))
            {
                FailMemory.Note(bot, lease.Key, EndCause.Revoked, GameClock.Now, null, 0f);
                CloseForBoard("原版重排了醫官的工作，巡房重新排");
                return;
            }
            Close(string.IsNullOrEmpty(why) ? "醫官被叫走了" : $"醫官被叫走了：{why}");
        }

        /// <summary>The round's caregiver can't go on (board mode): it closes, and the next round may start at once with another.</summary>
        private static void CloseForBoard(string why)
        {
            Close(why);
            lastStart = double.NegativeInfinity;
        }
    }
}
