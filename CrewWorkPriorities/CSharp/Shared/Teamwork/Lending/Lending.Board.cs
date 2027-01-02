// contract 2.22.7 C0 (SPEC-2.22.7 §3.7, BoardJobs wave 2); body K2. App/BoardKinds.Logistics calls Publish once a second as a
// board-job source (its own try and perf slot). An everyday loan (Lending.Request without life: the escort's kit, the miner's
// cutter, the everyday gear's surplus) is one job per borrower and kind (ErrandSource.Lending 37, Target a stable number for
// the pair, Rest at the old priority Teamwork.SupplyPriority, class Support, 0 lives: A-7.5; NoDecline when the borrower is a
// player: WorkNeeds.ForPlayer). The appraisal is the lender's fit (a managed bot at home, free hands, not hurt, no other loan,
// haul or site work) and that it carries one it isn't using (a surplus one for the everyday gear), then the walk to the
// borrower; the grant runs 2.22.6's AIObjectiveHandOver (it ranks itself at SupplyPriority), timed out after 90 s; the end is
// 2.22.6's Settle, plus the failure memory's Refused for that lender (90 s: 2.22.6's RefusedTime). The life-saver for CPR
// stays the direct hand-over (Life work, at once), and asking a player stays as it was.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): lending to a crewmate as wave-2 board jobs.</summary>
    internal static partial class Lending
    {
        /// <summary>The board's source number of lending (ErrandSource.Lending).</summary>
        private const int Source = (int)ErrandSource.Lending;
        /// <summary>The report group (the round line 雜務's 借出).</summary>
        private const string Group = "借出";
        /// <summary>A loan asked for and not asked again within this long leaves the board (the callers ask every few seconds).</summary>
        private const double WantFor = 15.0;
        /// <summary>
        /// 2.22.7 review (experience-10): seconds a loan may stay asked for with no bot granted before the ask falls through to
        /// the 2.22.6 player ask (every bot that carries one may be busy with higher work, and the board then never grants it).
        /// </summary>
        private const double Unanswered = 30.0;

        /// <summary>One borrower's loan of one kind: its job and what fits.</summary>
        private sealed class LoanJob
        {
            /// <summary>Who needs it.</summary>
            public Character Borrower;
            /// <summary>The kind's key (the caller's).</summary>
            public string Key;
            /// <summary>The kind in words.</summary>
            public string Label;
            /// <summary>What fits (the last caller's test).</summary>
            public Func<Item, bool> Match;
            /// <summary>Only what the lender has too many of (the everyday gear).</summary>
            public bool Surplus;
            /// <summary>Its board job (built once).</summary>
            public BoardJob Job;
            /// <summary>The run's abort rule (built once).</summary>
            public Func<BoardLease, string> Abort;
            /// <summary>The run's done rule (built once).</summary>
            public Func<BoardLease, bool> Done;
            /// <summary>When it was last asked for.</summary>
            public double WantAt;
            /// <summary>How many that fit he had when he last asked (2.26.2: one more, from wherever, and the need is met).</summary>
            public int Had;
            /// <summary>When the current unanswered asking began (NaN: none; 2.22.7 review experience-10).</summary>
            public double AskingSince = double.NaN;
        }

        /// <summary>The loan jobs made so far by borrower and kind.</summary>
        private static Dictionary<(Character Bot, string Key), LoanJob> loanJobs => Mine.loanJobs;
        /// <summary>A small number per kind key, so a borrower's kinds get distinct board keys.</summary>
        private static Dictionary<string, int> keyIds => Mine.keyIds;

        /// <summary>
        /// Once a second (BoardJobs.Sources, &lt;BoardFixes jobswave2&gt; and &lt;Lending enabled&gt;): the loans asked for lately as
        /// board jobs, not in a fight or with boarders aboard (as 2.22.6). No allocation once a loan's job exists.
        /// </summary>
        internal static void Publish(double now)
        {
            if (BoardJobs.Wave2 && Config.Enabled && Config.IsAuthority) { PublishWelder(now); }
            if (!BoardJobs.Wave2 || !Settings.Enabled || !Config.Enabled || !Config.IsAuthority || loanJobs.Count == 0 || !SafeToLend) { return; }
            foreach (var lj in loanJobs.Values)
            {
                if (!Open(lj, now)) { continue; }
                lj.Job.Offer = OfferOf(lj);
                BoardJobs.Publish(lj.Job);
            }
        }

        /// <summary>The loan's offer (NoDecline for a player borrower).</summary>
        private static WorkOffer OfferOf(LoanJob lj) =>
            BoardJobs.ChoreOffer(TargetOf(lj), Source, $"借給{lj.Borrower.Name}：{lj.Label}", "Lending", Teamwork.SupplyPriority, WorkClass.Support, lj.Borrower.CurrentHull,
                needs: lj.Borrower.IsPlayer ? WorkNeeds.ForPlayer : WorkNeeds.None);

        /// <summary>The pair's board target: the borrower's entity id and the kind's number (distinct per kind, stable this round).</summary>
        private static int TargetOf(LoanJob lj)
        {
            if (!keyIds.TryGetValue(lj.Key, out int n))
            {
                n = keyIds.Count + 1;
                keyIds[lj.Key] = n;
            }
            return (lj.Borrower.ID << 8) | (n & 0xFF);
        }

        /// <summary>
        /// The loan is still asked for: fresh, the borrower there, nobody bringing it yet, not refused a while, and (2.26.2) he hasn't got
        /// one since he asked: on 12-22 three crewmates one after the other gave one miner their cutters, within the 15 s of one ask.
        /// </summary>
        private static bool Open(LoanJob lj, double now)
        {
            var id = (lj.Borrower, lj.Key);
            return now - lj.WantAt <= WantFor && CanBorrow(lj.Borrower) && !loans.ContainsKey(id) && !OnTheWay(lj.Borrower, lj.Match) && !(refused.TryGetValue(id, out double until) && now < until) &&
                CountOf(lj) <= lj.Had;
        }

        /// <summary>How many the borrower has on him that would do.</summary>
        private static int CountOf(LoanJob lj) => lj.Borrower.Inventory.FindAllItems(lj.Match, recursive: true).Count;

        /// <summary>
        /// The ask, with &lt;BoardFixes jobswave2&gt; on: the loan's job is wanted; true when some crewmate could bring one (the
        /// board picks who), false: nobody carries one (then the player may be asked).
        /// </summary>
        private static bool Want(Character borrower, string key, string label, Func<Item, bool> match, bool surplus, double now)
        {
            var lj = StateOf(borrower, key, label, match, surplus);
            if (double.IsNaN(lj.AskingSince) || now - lj.WantAt > WantFor) { lj.AskingSince = now; }
            lj.WantAt = now;
            lj.Had = CountOf(lj);
            if (now - lj.AskingSince > Unanswered && !BoardJobs.Busy(lj.Job.Offer.Key)) { return false; }
            foreach (var c in Character.CharacterList)
            {
                if (LenderFits(c, lj, out _)) { return true; }
            }
            // An unanswerable request must not compete with the next usable treatment.
            lj.WantAt = double.NegativeInfinity;
            return false;
        }

        /// <summary>The old pick (jobswave2 off): the loan's job started for <paramref name="lender"/> through BoardJobs.Legacy.</summary>
        private static bool Lend(Character borrower, string key, string label, Func<Item, bool> match, bool surplus, Character lender, double now)
        {
            var lj = StateOf(borrower, key, label, match, surplus);
            lj.WantAt = now;
            lj.Had = CountOf(lj);
            // R36 kept jobswave2 2.23
            return BoardJobs.Legacy(lj.Job, () => lender);
        }

        /// <summary>The loan's job and state (made once per borrower and kind; the label and test as last asked).</summary>
        private static LoanJob StateOf(Character borrower, string key, string label, Func<Item, bool> match, bool surplus)
        {
            var id = (borrower, key);
            if (loanJobs.TryGetValue(id, out var lj))
            {
                lj.Label = label;
                lj.Match = match;
                lj.Surplus = surplus;
                return lj;
            }
            lj = new LoanJob { Borrower = borrower, Key = key, Label = label, Match = match, Surplus = surplus };
            var state = lj;
            lj.Abort = lease => AbortLoan(state);
            lj.Done = lease => loans.TryGetValue((state.Borrower, state.Key), out var l) && l.Objective.HandedOver && l.Objective.Recipient == state.Borrower;
            lj.Job = new BoardJob
            {
                Offer = OfferOf(lj),
                Appraise = (bot, offer) => LenderFits(bot, state, out _) || LendingNow(bot, state)
                    ? BoardJobs.ChoreAppraisal(bot, state.Borrower.CurrentHull, Weights.Default.DefaultWork, WorkClass.Support)
                    : Appraisal.Blocked("身上沒有能借的或走不開"),
                ActFor = bot => ActFor(bot, state),
                Wanted = () => Settings.Enabled && (loans.ContainsKey((state.Borrower, state.Key)) || Open(state, GameClock.Now)),
                Closed = (bot, cause, why) => Closed(state, bot, cause, why),
                Group = Group,
            };
            loanJobs[id] = lj;
            return lj;
        }

        /// <summary>This bot is the one bringing this loan now.</summary>
        private static bool LendingNow(Character bot, LoanJob lj) => loans.TryGetValue((lj.Borrower, lj.Key), out var l) && l.Lender == bot;

        /// <summary>
        /// The bot may lend: a managed bot of ours at home with free hands, not hurt, no other loan, haul or site work, carrying
        /// one it isn't using (a surplus one for the everyday gear). FindLender's rule without the busy test (the board's).
        /// </summary>
        private static bool LenderFits(Character c, LoanJob lj, out Item item)
        {
            item = null;
            var borrower = lj.Borrower;
            if (c == borrower || !CanBorrow(c) || !CanBorrow(borrower) || c.TeamID != borrower.TeamID) { return false; }
            if (!CanVolunteer(c, borrower)) { return false; }
            if (c.AIController is not HumanAIController || Casualty.IsWounded(c) || Haul.Of(c) != null || SiteWork.Of(c) != null) { return false; }
            foreach (var l in loans.Values)
            {
                if (l.Lender == c) { return false; }
            }
            // 2.22.7 review (jobs-14): one cached filter, its state in two fields (no closure per appraisal).
            fitsLender = c;
            fitsJob = lj;
            try { item = c.Inventory.FindItem(LendFilter, recursive: true); }
            finally { fitsLender = null; fitsJob = null; }
            return item != null;
        }

        /// <summary>The lender <see cref="LendFilter"/> looks in (set around each FindItem).</summary>
        private static ref Character fitsLender => ref Mine.fitsLender;
        /// <summary>The loan <see cref="LendFilter"/> looks for (set around each FindItem).</summary>
        private static ref LoanJob fitsJob => ref Mine.fitsJob;
        /// <summary>One item the lender may lend for the loan: it matches, legitimate, not in use, surplus when asked.</summary>
        private static readonly System.Func<Item, bool> LendFilter = i =>
            fitsJob != null && Offerable(fitsLender, fitsJob.Borrower, i, fitsJob.Match, fitsJob.Surplus);

        /// <summary>
        /// The grant (or the old pick): nobody bringing it yet, the lender fit with one to lend, then 2.22.6's hand-over at the
        /// supply priority, with its lines. Null: not now.
        /// </summary>
        private static Actuation ActFor(Character bot, LoanJob lj)
        {
            double now = GameClock.Now;
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || !Open(lj, now) || !LenderFits(bot, lj, out var item)) { return null; }
            var objective = new AIObjectiveHandOver(bot, manager, item, lj.Borrower, Teamwork.SupplyPriority,
                () => MayLend(bot, lj.Borrower, item, lj.Match, lj.Surplus) && CountOf(lj) <= lj.Had);
            loans[(lj.Borrower, lj.Key)] = new Loan { Lender = bot, Item = item, Objective = objective, Started = now, Job = lj.Job };
            lj.AskingSince = double.NaN;
            var borrower = lj.Borrower;
            Log.Line($"[CWP 借用] {borrower.Name} 缺{lj.Label}，櫃子裡沒有 → {bot.Name} 把身上的 {item.Name} 送過去", Color.LightBlue);
            Speech.Say(borrower, Talk.Report, Topic.Teamwork, $"{bot.DisplayName}，船上沒有多的{lj.Label}，你的借我用一下。", $"cwpborrow{lj.Key}{borrower.ID}", 30f);
            Speech.Say(bot, Talk.Report, Topic.Teamwork, $"好，{borrower.DisplayName}，我把{item.Name}拿過去給你。", $"cwplend{lj.Key}{bot.ID}", 30f, delay: 1.5f);
            return new Actuation { Make = (l, m) => objective, Abort = lj.Abort, Done = lj.Done };
        }

        /// <summary>The run's own stop: the borrower gone, the thing gone, or 90 s (2.22.6's timeout).</summary>
        private static string AbortLoan(LoanJob lj)
        {
            if (!loans.TryGetValue((lj.Borrower, lj.Key), out var loan) || loan.Job == null) { return null; }
            if (loan.Objective.HandedOver) { return null; }
            if (!CanBorrow(loan.Lender) || !CanBorrow(lj.Borrower) || loan.Lender.TeamID != lj.Borrower.TeamID) { return "對方不在了"; }
            if (loan.Item.Removed) { return "東西不見了"; }
            return GameClock.Now - loan.Started < Timeout ? null : $"超過 {Timeout:0} 秒";
        }

        /// <summary>
        /// The run ended (leased or legacy; 2.22.6's Settle): the borrower has it (lent), else not brought (the ask waits
        /// 90 s, and that lender is kept off it as long: the failure memory's Refused).
        /// </summary>
        private static void Closed(LoanJob lj, Character bot, EndCause cause, string why)
        {
            var id = (lj.Borrower, lj.Key);
            if (!loans.TryGetValue(id, out var loan) || loan.Lender != bot || loan.Job != lj.Job) { return; }
            loans.Remove(id);
            double now = GameClock.Now;
            if (loan.Objective.HandedOver && loan.Objective.Recipient == lj.Borrower)
            {
                lent++;
                lj.WantAt = double.NegativeInfinity; // one loan for one need: he asks again if he needs another
                Log.Line($"[CWP 借用] {lj.Borrower.Name} 拿到 {bot.Name} 借的 {loan.Item.Name}", Color.LightGreen);
                return;
            }
            if (!loan.Objective.IsCompleted) { loan.Objective.Abandon = true; }
            failed++;
            refused[id] = now + RefusedTime;
            if (!BoardJobs.Interrupted(cause)) { FailMemory.Note(bot, lj.Job.Offer.Key, EndCause.Refused, now, why, (float)RefusedTime); }
            Log.Line($"[CWP 借用] {bot.Name} 沒送到 {loan.Item.Name} 給 {lj.Borrower.Name}（{why}）", Color.Orange);
        }
    }
}
