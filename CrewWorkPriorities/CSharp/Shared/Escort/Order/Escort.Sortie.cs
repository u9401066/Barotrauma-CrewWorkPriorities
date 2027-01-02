// 2.22.8 K4 (SPEC-2.22.8 §3.6, D-8.18; <BoardFixes helpboard>, latched with Teamwork's help jobs). The reinforcement claim
// (errand 18) also ran with the water offers on: the send loop answers a charge no water or vessel publisher covers
// (VesselGap), and a board sortie kept out there with its charge was claimed as a reinforcement (NeedsClaim). With helpboard on
// and the board's jobs on, both go through the board instead:
//   a send    one Station job per open hand of the charge (Sub = ErrandSource.Sortie 18; Target = the charge's id + hand × 65536,
//             so each hand has its own key), appraised by PickReinforcement's rules (the roster's far-work tether, the old
//             legacy test, a spare hand aboard or near the charge outside, no sortie or escort yet, a suit to be had), its
//             score as seconds (APPROX); the grant starts the same guard escort (StartSortie) and the same lines.
//   a kept    a job pinned to the bot that stays out with its charge (Target = the bot's id + 8 × 65536), whose run is its escort.
// The sortie's own lifecycle (UpdateReinforce: back aboard, the charge gone, its vessel firing again) still ends it; the
// lease follows its objective. helpboard off: the pick and the claim as in 2.22.7 (Escort.Reinforce.cs, tagged legacy).
// Published from Teamwork.HelpJobs (the helpboard source), once a second. 2.22.9 K3 (SPEC-2.22.9 §3.10): an open hand's grant
// counts against the WaterFromAboard budget with the water places (SortieBudget, read by the Job kind's spec through
// BoardJobs.JobBudget, wired in App); the per-cell floor is Boarding.Water.SpareHands. APPROX A-9.3 as in Boarding.WaterWay.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K4): the reinforcement sorties as board jobs (helpboard).</summary>
    internal static partial class Escort
    {
        /// <summary>The report group of the sortie jobs.</summary>
        private const string SortieGroup = "增援";
        /// <summary>A call the send loop no longer renews is withdrawn after this many seconds (APPROX: its 3 s send interval, with slack).</summary>
        private const double SortieFresh = 8.0;
        /// <summary>The hand number of a kept sortie's key (above any reinforcement count: the setting's maximum is 6).</summary>
        private const int KeptHand = 8;
        /// <summary>APPROX: the old pick's score (weapons skill, a gun, a suit, the distance) as seconds below this base.</summary>
        private const float ScoreBase = 300f;

        /// <summary>One published call: a hand for a charge, or a kept sortie's bot.</summary>
        private sealed class SortieCall
        {
            /// <summary>The one in trouble.</summary>
            public Character Charge;
            /// <summary>Why the party needs hands (the send loop's reading).</summary>
            public string Why;
            /// <summary>Who asked over the radio (null: nobody up).</summary>
            public Character Caller;
            /// <summary>The hostiles counted on the party.</summary>
            public int Foes;
            /// <summary>Sent while the water offers are live (VesselGap): the old loop's gap count.</summary>
            public bool Gap;
            /// <summary>A kept sortie's bot (null: an open hand).</summary>
            public Character Kept;
            /// <summary>Last renewed.</summary>
            public double Seen;
            /// <summary>Enough of the crew stays aboard to spare one (this second's count).</summary>
            public bool Spare;
            /// <summary>The board job (built once).</summary>
            public BoardJob Job;
        }

        /// <summary>The calls by job target.</summary>
        private static Dictionary<int, SortieCall> sortieCalls => Mine.sortieCalls;
        /// <summary>Targets to forget (reused).</summary>
        private static readonly List<int> sortieGone = new List<int>();
        /// <summary>The roster's far-work need of a sortie (a tethered bot, the ship's watch, stays aboard), as PickReinforcement's.</summary>
        private static readonly FreeNeed SortieNeed = new FreeNeed(WorkKind.Errand, WorkClass.Station, float.NaN, null, FreeFlags.Far | FreeFlags.MainSub,
            FreeClaims.Unfit | FreeClaims.Caregiver | FreeClaims.FireTeam | FreeClaims.Rescuer | FreeClaims.Buddy | FreeClaims.Breach);

        /// <summary>The sorties go through the board: helpboard on for this round (Teamwork's latch) and the board's jobs on.</summary>
        internal static bool SortieOnBoard => Teamwork.HelpSwitch && BoardJobs.On;

        /// <summary>The job's key of a hand for a charge (or of a kept sortie's bot): the entity id plus the hand above 16 bits.</summary>
        private static int SortieTarget(Character who, int hand) => who.ID + (hand << 16);

        /// <summary>
        /// The send loop found a party in need (helpboard): its open hands are renewed as calls (Settings.Reinforcements minus
        /// the sorties it has, each hand's key not held). No allocation once the calls exist.
        /// </summary>
        private static void CallSortie(Character charge, string why, Character caller, int foes, bool gap, double now)
        {
            int open = Settings.Reinforcements - SentTo(charge);
            for (int hand = 0; hand < Settings.Reinforcements && open > 0; hand++)
            {
                int target = SortieTarget(charge, hand);
                if (BoardJobs.Busy(new WorkKey(WorkKind.Job, target, (int)ErrandSource.Sortie))) { continue; }
                open--;
                var call = CallOf(target, charge, null);
                call.Why = why;
                call.Caller = caller;
                call.Foes = foes;
                call.Gap = gap;
                call.Seen = now;
            }
        }

        /// <summary>A board sortie whose lease ended stays out with its charge (helpboard): a job pinned to its bot holds it.</summary>
        private static void KeepSortie(Sortie s, double now)
        {
            var call = CallOf(SortieTarget(s.Bot, KeptHand), s.Charge, s.Bot);
            call.Seen = now;
        }

        /// <summary>The call on a target (made once).</summary>
        private static SortieCall CallOf(int target, Character charge, Character kept)
        {
            if (sortieCalls.TryGetValue(target, out var call) && call.Charge == charge && call.Kept == kept) { return call; }
            call = new SortieCall { Charge = charge, Kept = kept };
            var state = call;
            call.Job = new BoardJob
            {
                Appraise = (bot, offer) => AppraiseSortie(state, bot),
                Act = lease => ActSortie(state, lease),
                Wanted = () => SortieOnBoard && (FreshCall(state, GameClock.Now) || SortieOf(state) != null),
                Ended = (lease, end, why) => SortieEnded(state, lease),
                Priority = () => ReinforcePriority,
                Group = SortieGroup,
                OwnSortie = true,
                Need = offer => ContinuationNeed(offer, state.Kept != null && Fixes.OwnSortie.On),
            };
            sortieCalls[target] = call;
            return call;
        }

        /// <summary>
        /// Once a second (Teamwork.HelpJobs, helpboard): the calls renewed lately, and the kept sorties, published; the rest
        /// forgotten (a held one stays while its sortie lives).
        /// </summary>
        internal static void PublishSorties(double now)
        {
            if (sortieCalls.Count == 0) { return; }
            sortieGone.Clear();
            bool on = SortieOnBoard && Config.Enabled && Config.IsAuthority;
            bool spare = on && SpareAboard();
            foreach (var pair in sortieCalls)
            {
                var call = pair.Value;
                var key = new WorkKey(WorkKind.Job, pair.Key, (int)ErrandSource.Sortie);
                bool live = call.Kept != null ? KeptLive(call) : FreshCall(call, now);
                if (!on || !live)
                {
                    if (!BoardJobs.Busy(key)) { sortieGone.Add(pair.Key); }
                    continue;
                }
                call.Spare = spare;
                var offer = new WorkOffer(key, $"增援 → {call.Charge.Name}", "Escort", LeaseRules.ClassValue(WorkClass.Station), cls: WorkClass.Station,
                    needs: WorkNeeds.Far, ttl: 3f);
                call.Job.Offer = call.Kept != null ? offer.WithPinnedTo(call.Kept.ID) : offer;
                BoardJobs.Publish(call.Job);
            }
            foreach (int target in sortieGone) { sortieCalls.Remove(target); }
            sortieGone.Clear();
        }

        /// <summary>A previous request cannot send another hand after the leader has come home or cover has taken over.</summary>
        private static bool FreshCall(SortieCall call, double now) =>
            call.Kept == null && Reinforcing && !Gone(call.Charge) && IsAway(call.Charge) && now - call.Seen <= SortieFresh &&
            (!Boarding.Water.Live || VesselGap(call.Charge));

        /// <summary>A kept sortie still out with its charge as a reinforcement (not a board one any more).</summary>
        private static bool KeptLive(SortieCall call) =>
            sorties.TryGetValue(call.Kept, out var s) && !s.Board && s.Charge == call.Charge && !s.Objective.Abandon &&
            call.Kept.AIController is HumanAIController ai && !HasPlayerOrders(ai.ObjectiveManager);

        /// <summary>Only the bot already running this job can renew it through its own automatic order.</summary>
        internal static FreeNeed ContinuationNeed(WorkOffer offer, bool own) =>
            own && offer.PinnedTo != 0 ? FreeNeed.For(offer).With(FreeFlags.AllowOrdered) : FreeNeed.For(offer);

        /// <summary>The sortie the call's lease started or keeps (null: none now).</summary>
        private static Sortie SortieOf(SortieCall call)
        {
            foreach (var s in sorties.Values)
            {
                if (s.Charge == call.Charge && !s.Board && !s.Objective.Abandon && (call.Kept == null || s.Bot == call.Kept)) { return s; }
            }
            return null;
        }

        /// <summary>
        /// The spare-hands floor: one more may leave while the able crew aboard, less the water holders and the sorties still
        /// aboard on their way out, leaves Settings.KeepAboard (Boarding.Water.SpareHands; 2.22.9: the same count whether or
        /// not the water offers are live, so the sorties already leaving always count).
        /// </summary>
        private static bool SpareAboard() => Boarding.Water.SpareHands() > 0;

        /// <summary>
        /// 2.22.9 K3 (§3.10): the budget of a Job key. An unheld open hand of a sortie call takes one more bot from aboard: the
        /// WaterFromAboard group, cap the spare hands (shared with the water places). A held hand, a kept sortie (its bot is out
        /// already) and every other job: none. Recheck 4 (r4b-2): a hand held by a bot still aboard is net zero (none); one
        /// whose holder is already out counts its grant to another bot (GrantBudget.HolderAway). Read before the solve's grants
        /// are applied.
        /// </summary>
        internal static GrantBudget SortieBudget(WorkKey key)
        {
            if (key.Kind != WorkKind.Job || key.Sub != (int)ErrandSource.Sortie || !sortieCalls.TryGetValue(key.Target, out var call) ||
                call.Kept != null) { return GrantBudget.NoBudget; }
            var holder = Leases.Holder(key)?.Bot;
            if (holder != null && HomeScope.IsAtHome(holder)) { return GrantBudget.NoBudget; }
            return new GrantBudget(BudgetGroup.WaterFromAboard, Math.Max(0, Boarding.Water.SpareHands()), holderAway: holder != null);
        }

        /// <summary>
        /// PickReinforcement's rules for one bot as blocks; its score (weapons skill, a gun, a suit, not off a post or the
        /// captain, the distance, already near) as seconds below <see cref="ScoreBase"/> (APPROX). A kept call: its bot only.
        /// </summary>
        private static Appraisal AppraiseSortie(SortieCall call, Character c)
        {
            var charge = call.Charge;
            if (call.Kept != null) { return c == call.Kept && KeptLive(call) ? new Appraisal(0f, true, 0f, default, 0f, 0f) : Appraisal.Blocked("不是這個人的護衛"); }
            if (!FreshCall(call, GameClock.Now) || Declined(c, charge)) { return Appraisal.Blocked("不需要支援了"); }
            if (c == charge || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { return Appraisal.Blocked("不歸 CWP 管"); }
            if (!WorldState.IsAvailable(c) || HasActiveOrders(ai.ObjectiveManager) || WorldState.IsCaregiver(c) || Casualty.IsWounded(c) || Triage.OffDuty(c) ||
                FireFighting.IsAssigned(c) || OutsideRescue.IsRescuer(c) || BuddyAid.IsHelping(c) || SelfRescue.IsBreaching(c)) { return Appraisal.Blocked("走不開"); }
            if (Roster.TetherWhyNot(c, SortieNeed) is string tether) { return Appraisal.Blocked(tether); }
            bool near = c.CurrentHull == null && c.Submarine == null && Vector2.DistanceSquared(c.WorldPosition, charge.WorldPosition) < NearOutside * NearOutside;
            if (!near && !(call.Spare && HomeScope.IsAtHome(c))) { return Appraisal.Blocked(call.Spare ? "不在船上" : $"船上至少留 {Settings.KeepAboard} 人"); }
            if (sorties.ContainsKey(c) || Of(c) != null) { return Appraisal.Blocked("已經在護衛別人"); }
            bool suited = HumanAIController.HasDivingSuit(c, OutsideRescue.MinTank, true, true);
            if (!suited && !OutsideRescue.SuitObtainable(c)) { return Appraisal.Blocked("沒有能穿的潛水衣"); }
            bool gun = Armory.FieldGun(c) != null;
            float score = c.GetSkillLevel(Tags.WeaponsSkill) + (gun ? 30f : 0f) + (suited ? 15f : 0f)
                - (Gunnery.HoldsPost(c) ? 40f : 0f) - (c.Info?.Job?.Prefab?.Identifier == CaptainJob ? 50f : 0f)
                - Math.Min(Vector2.Distance(c.WorldPosition, charge.WorldPosition) / 100f, 30f) + (near ? 100f : 0f);
            return new Appraisal(Math.Max(0f, ScoreBase - score), false, 0f, default, 0f, 0f);
        }

        /// <summary>
        /// The grant: an open hand starts the guard escort (StartSortie, the send loop's lines); a kept call's run is the escort
        /// its bot already has. Null: nothing to do now.
        /// </summary>
        private static Actuation ActSortie(SortieCall call, BoardLease lease)
        {
            var bot = lease?.Bot;
            var charge = call.Charge;
            if (bot?.AIController is not HumanAIController || !SortieOnBoard || charge.Removed || charge.IsDead) { return null; }
            if (call.Kept != null)
            {
                return bot == call.Kept && KeptLive(call) && sorties.TryGetValue(bot, out var kept)
                    ? new Actuation { Make = (l, m) => !KeptLive(call) || kept.Objective.Abandon ? null : kept.Objective }
                    : null;
            }
            if (sorties.ContainsKey(bot) || SentTo(charge) >= Settings.Reinforcements) { return null; }
            return new Actuation { Make = (l, m) => StartCalled(call, bot, m) };
        }

        /// <summary>The granted hand sets out: the send loop's guard escort, its count and its lines.</summary>
        private static AIObjective StartCalled(SortieCall call, Character bot, AIObjectiveManager manager)
        {
            var charge = call.Charge;
            double now = GameClock.Now;
            if (!FreshCall(call, now) || !MayStart(bot, manager, charge, water: true) || sorties.ContainsKey(bot) ||
                SentTo(charge) >= Settings.Reinforcements || ReadParty(charge, null, out _, out _) == null) { return null; }
            var sortie = StartSortie(bot, manager, charge, GuardOption, board: false, now);
            if (sortie == null) { return null; }
            NoteSend(now, gap: call.Gap);
            float meters = Vector2.Distance(bot.WorldPosition, charge.WorldPosition) / 100f;
            CrewWorkPriorities.Log.Key(LogArea.Combat, $"[CWP 增援] {charge.Name} {call.Why} → 派 {bot.Name} 帶武器出艙（{meters:0} 公尺，武器 {bot.GetSkillLevel(Tags.WeaponsSkill):0}；工作板）", Color.LightBlue);
            if (call.Caller != null && call.Caller.IsBot)
            {
                Speech.Say(call.Caller, Talk.Alert, Topic.Escort, Lines.Get("water.ask", "[charge]被[n]個敵人圍住，請求支援！", ("charge", charge.DisplayName), ("n", call.Foes.ToString())),
                    $"cwpreinforceask{charge.ID}", null, Speech.LifeWarning, 30f, crew: true);
            }
            Speech.Say(bot, Talk.Report, Topic.Escort, Lines.Get("water.go", "我帶武器出去支援[charge]！", ("charge", charge.DisplayName)), $"cwpreinforce{charge.ID}", 30f, crew: true, fresh: true);
            FiringLanes.Announce(bot, charge);
            return sortie.Objective;
        }

        /// <summary>
        /// A call's lease ended. Its sortie ended by its own rule (back aboard, the charge gone): no back-off for the bot (the
        /// actuator noted the abandoned escort as a failure). Its run stopped while the sortie goes on (the lease called it
        /// away): the sortie sees its objective gone and ends as for another order.
        /// </summary>
        private static void SortieEnded(SortieCall call, BoardLease lease)
        {
            var bot = lease?.Bot;
            if (bot == null) { return; }
            if (!sorties.TryGetValue(bot, out var s) || s.Charge != call.Charge) { FailMemory.Note(bot, lease.Key, EndCause.Done, GameClock.Now, "增援結束"); }
        }
    }
}
