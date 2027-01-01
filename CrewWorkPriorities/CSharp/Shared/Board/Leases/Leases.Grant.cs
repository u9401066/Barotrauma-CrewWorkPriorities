using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Granting: the owner's request and draft, the clearing's award, admission against what the bot holds, the hand-over.</summary>
    internal static partial class Leases
    {
        /// <summary>A player is never assigned (the refusal's words).</summary>
        internal const string PlayerRefusal = "玩家只觀察，不指派";
        /// <summary>An open, read-only offer is never granted (2.21.1 S1: the refusal's words).</summary>
        internal const string AdvisoryRefusal = "只供檢視";
        /// <summary>A bot that just handed the task over as stuck isn't given it again while someone else can take it (the refusal's words).</summary>
        internal const string StalledRefusal = "剛才卡住過不去，換人";

        /// <summary>
        /// Request and Draft: player and kind checks, the heartbeat for a key the bot already holds, the mind's verdict (not
        /// for a draft; a decline only stands while someone else could take it and no floor applies), admission, the grant.
        /// </summary>
        private static AdmitVerdict Ask(Character bot, in WorkOffer offer, in FreeNeed need, string reason, AIObjective objective, Func<bool> presence,
            Action<BoardLease, LeaseEnd, string> ended, bool draft, out BoardLease lease, out string why)
        {
            lease = null;
            if (bot == null) { why = "沒有人"; return AdmitVerdict.Refuse; }
            if (PlayerWatch.IsHuman(bot) || bot.IsPlayer) { why = PlayerRefusal; return AdmitVerdict.Refuse; }
            if (!Config.IsManagedBot(bot)) { why = "不是受管理的 bot"; return AdmitVerdict.Refuse; }
            if (Facts.Unavailable(bot, Holder(offer.Key)?.Bot == bot, liveOnly: offer.Class == WorkClass.Life)) { why = "其他模組已保留或暫不接單"; return AdmitVerdict.Refuse; }
            var kind = offer.Key.Kind;
            if (offer.Key.IsEmpty || !WorkBoard.IsOn(kind)) { why = "工作板沒開"; return AdmitVerdict.Refuse; }
            // 2.21.1 (S1): an open, read-only offer is on the feed to be seen, never granted.
            if (offer.Advisory) { why = AdvisoryRefusal; return AdmitVerdict.Refuse; }
            double now = GameClock.Now;
            if (byKey.TryGetValue(offer.Key, out var held) && held.Bot == bot)
            {
                Again(held, offer, need, objective, presence, ended, now);
                lease = held;
                why = held.Reason;
                return AdmitVerdict.Grant;
            }
            // A site's life-floor pass found nobody else by its own whole test: no alternative, whatever the common part counts.
            int alternatives = (need.Flags & FreeFlags.LifeFloor) != 0 && offer.Class <= WorkClass.Ship ? 0 : Roster.Alternatives(need, bot, offer.Key);
            // 2.21.1 (4f, 4d): a bot that just handed this task over as stuck said "換人吧": someone else, while someone else can.
            if (!draft && alternatives > 0 && StalledRecently(bot, offer.Key)) { why = StalledRefusal; return AdmitVerdict.Refuse; }
            // 2.22.2 (C0): the failure memory's block (null delegate on the base: nothing changes).
            if (!draft && Blocked?.Invoke(bot, offer.Key, now) is string blocked) { why = blocked; return AdmitVerdict.Refuse; }
            var verdict = MindVerdict.Neutral;
            if (!draft)
            {
                verdict = Minds.Consider(bot, offer, alternatives);
                if (verdict.Declines)
                {
                    if (!Floor(offer, alternatives))
                    {
                        // Said and journalled by Consider when the decline began (once per hold), not again on every re-ask.
                        why = $"{bot.Name} 不肯：{ReasonWords(verdict.Reason)}";
                        Journal.Declined(bot, offer.Label, ReasonWords(verdict.Reason));
                        return AdmitVerdict.Refuse;
                    }
                    // The floor: a clock, a player, a chore or nobody else; the mind may grumble, not refuse.
                    verdict = new MindVerdict(MindAct.Reluctant, verdict.Reason);
                }
            }
            var admit = Admit(bot, offer, now, alternatives);
            if (!admit.Granted)
            {
                why = admit.Reason;
                return AdmitVerdict.Refuse;
            }
            string text = string.IsNullOrEmpty(reason) ? admit.Reason : reason;
            lease = Grant(bot, offer, need, admit, text, objective, presence, ended, draft, now);
            if (draft) { Minds.Voice(bot, new MindVerdict(MindAct.Drafted), offer); }
            else if (verdict.Act == MindAct.Reluctant || verdict.Act == MindAct.Volunteer) { Minds.Voice(bot, verdict, offer); }
            why = lease.Reason;
            return admit.Verdict;
        }

        /// <summary>
        /// The clearing house's grant (WorkBoard's tick): admitted once more against the bot's leases as a referee (the
        /// clearing applies the same rules in matrix form); its lines are voiced at the holder's next Apply. Null: refused
        /// (<paramref name="why"/> says why).
        /// </summary>
        internal static BoardLease Award(Character bot, in WorkOffer offer, in FreeNeed need, string reason, bool drafted, MindVerdict verdict, out string why)
        {
            if (bot == null || PlayerWatch.IsHuman(bot) || bot.IsPlayer || !Config.IsManagedBot(bot)) { why = PlayerRefusal; return null; }
            if (Facts.Unavailable(bot, Holder(offer.Key)?.Bot == bot, liveOnly: offer.Class == WorkClass.Life)) { why = "其他模組已保留或暫不接單"; return null; }
            if (offer.Advisory) { why = AdvisoryRefusal; return null; }
            double now = GameClock.Now;
            if (byKey.TryGetValue(offer.Key, out var held) && held.Bot == bot)
            {
                held.Offer = offer;
                Reclass(held, offer);
                Reworth(held, offer);
                why = held.Reason;
                return held;
            }
            // Alternatives 0: the clearing's candidates passed Roster.WhyNot, whose tether test refuses a life beyond the tether
            // while an untethered bot could take it, so a tethered winner of a Life task is the life floor (drop the tether).
            var admit = Admit(bot, offer, now, alternatives: 0);
            if (!admit.Granted)
            {
                why = admit.Reason;
                return null;
            }
            var lease = Grant(bot, offer, need, admit, reason, null, null, null, drafted, now);
            lease.Solved = true;
            var copy = offer;
            if (drafted) { WorkBoard.Queue(bot, offer.Key.Kind, () => Minds.Voice(bot, new MindVerdict(MindAct.Drafted), copy)); }
            else if (verdict.Act == MindAct.Reluctant || verdict.Act == MindAct.Volunteer) { WorkBoard.Queue(bot, offer.Key.Kind, () => Minds.Voice(bot, verdict, copy)); }
            why = lease.Reason;
            return lease;
        }

        /// <summary>A decline doesn't stand (the floor): no decline on a clock or for a player, never on a chore, never without an alternative.</summary>
        internal static bool Floor(in WorkOffer offer, int alternatives) => offer.NoDecline || offer.Class == WorkClass.Chore || alternatives <= 0;

        /// <summary>
        /// The task's class changed since the grant (a patient who could wait goes into arrest): the lease takes the offer's
        /// class and worth, so its park and expiry limits, the sweep's fitness rule and others' admission follow the task now.
        /// </summary>
        private static void Reclass(BoardLease held, in WorkOffer offer)
        {
            if (held.Class == offer.Class) { return; }
            Journal.Verbose(Journal.Board, $"{held.Label}（{held.Bot?.Name}）：{Journal.ClassWords(held.Class)} → {Journal.ClassWords(offer.Class)}");
            held.Class = offer.Class;
            held.Worth = LeaseRules.Worth(offer.Class, offer.Value, offer.Clock, ClearingHouse.Horizon);
        }

        /// <summary>
        /// 2.21.1 (5b): asked again, the held lease's worth follows the offer's clock and value now (the stick, HeldWorth, is
        /// unchanged).
        /// </summary>
        private static void Reworth(BoardLease held, in WorkOffer offer) =>
            held.Worth = LeaseRules.Worth(offer.Class, offer.Value, offer.Clock, ClearingHouse.Horizon);

        /// <summary>The owner asked again for a key the bot holds: the latest offer, need, objective and probes; a beat only without any probe.</summary>
        private static void Again(BoardLease held, in WorkOffer offer, in FreeNeed need, AIObjective objective, Func<bool> presence,
            Action<BoardLease, LeaseEnd, string> ended, double now)
        {
            held.Offer = offer;
            Reclass(held, offer);
            Reworth(held, offer);
            held.Need = need;
            held.OwnerBeat = now;
            if (presence != null) { held.Presence = presence; }
            if (ended != null) { held.Ended = ended; }
            if (objective != null && objective != held.Objective) { Executor.Bind(held, objective); }
            // A repeated request says the owner still wants it, not that the bot is at it: with a presence test or an
            // objective, presence comes from those (a post left for other work must still park and expire, C-F1).
            if (held.Presence == null && held.Objective == null && Executor.Spec(held.Kind).Present == null) { held.LastBeat = now; }
        }

        /// <summary>
        /// Admission (LeaseRules.Admit) against the bot's live unparked exclusive or reserve lease and its tether. A tether
        /// asked by a bot that has one already is refused here (one per bot, parked or not).
        /// </summary>
        private static AdmitResult Admit(Character bot, in WorkOffer offer, double now, int alternatives)
        {
            var hold = WorkKinds.HoldOf(offer.Key.Kind);
            if (hold == LeaseHold.Tether && AnyTetherOf(bot) is BoardLease other && !other.Key.Equals(offer.Key))
            {
                return new AdmitResult(AdmitVerdict.Refuse, $"已經在{other.Label}");
            }
            var current = CurrentOf(bot);
            if (current != null && current.Key.Equals(offer.Key)) { current = null; }
            var tether = TetherOf(bot);
            if (tether != null && tether.Key.Equals(offer.Key)) { tether = null; }
            // A new tether asks where the bot's current work is; anything else where the offer is.
            var site = HullOf(offer.SiteHull);
            bool beyond = hold != LeaseHold.Tether ? Beyond(tether, site)
                : current != null && site != null && HullOf(current.Offer.SiteHull) is Hull at && at.Submarine != site.Submarine && !WorldState.IsCrewSub(at.Submarine);
            return LeaseRules.Admit(offer, current != null, current != null ? current.ToRow() : default, now, ClearingHouse.Horizon,
                tether != null, tether != null ? tether.ToRow() : default, beyond, alternatives);
        }

        /// <summary>
        /// Makes the lease: parks the bot's current lease (GrantAndPark) or drops its tether (GrantAndDropTether), hands the key
        /// over from another holder, puts the new lease in the tables, binds its objective, journals and queues OnGrant. 2.27.0: a
        /// job handed over starts only once its last holder's end has run (he puts down or counts what he carried); a life or the
        /// ship doesn't wait for that.
        /// </summary>
        private static BoardLease Grant(Character bot, in WorkOffer offer, in FreeNeed need, in AdmitResult admit, string reason, AIObjective objective,
            Func<bool> presence, Action<BoardLease, LeaseEnd, string> ended, bool drafted, double now)
        {
            var hold = WorkKinds.HoldOf(offer.Key.Kind);
            var lease = new BoardLease
            {
                Key = offer.Key,
                Class = offer.Class,
                Hold = hold,
                Bot = bot,
                GrantedAt = now,
                LastBeat = now,
                OwnerBeat = now,
                Presence = presence,
                Reason = reason ?? "",
                Worth = LeaseRules.Worth(offer.Class, offer.Value, offer.Clock, ClearingHouse.Horizon),
                Ended = ended,
                Offer = offer,
                Need = need,
                Drafted = drafted,
            };
            // 2.22.4 K2: the first state write goes through the mirror's door too (lint R30); the run begins once the id is set.
            SetState(lease, LeaseState.Travelling, "授予");
            if (hold == LeaseHold.Tether)
            {
                lease.TetherHull = HullOf(offer.SiteHull);
                lease.TetherWhy = $"在{lease.Label}";
            }
            // 4f: the walk it has now, the arrival ratio's denominator and the watchdog's first ETA.
            if (HullOf(offer.SiteHull) is Hull siteHull)
            {
                lease.Eta0 = HullChart.Seconds(bot, siteHull);
                SetOut(lease, siteHull.ID, lease.Eta0, now);
            }
            BoardLease parked = null;
            if (admit.Verdict == AdmitVerdict.GrantAndPark)
            {
                parked = byKey.TryGetValue(admit.Parked, out var p) && p.Bot == bot ? p : CurrentOf(bot);
                if (parked != null && parked.State != LeaseState.Parked) { ParkNow(parked, ParkCause.Preempted, $"先去{lease.Label}", lease, now); }
            }
            else if (admit.Verdict == AdmitVerdict.GrantAndDropTether && AnyTetherOf(bot) is BoardLease dropped)
            {
                End(dropped, LeaseEnd.Fallback, $"沒有別人能去：{lease.Label}", silent: false);
            }
            Character before = null;
            // One holder per key (a pinned key is its bot's own: another bot asking for it is a publisher's slip, handed over too).
            if (byKey.TryGetValue(offer.Key, out var old) && old.Bot != bot)
            {
                before = old.Bot;
                double gap = old.State == LeaseState.Parked ? now - old.ParkedAt : 0.0;
                // The reason is why the old holder left it (parked: its cause), else why the owner or the clearing chose the new one.
                string cause = old.State == LeaseState.Parked ? $"{old.Bot?.Name} {old.ParkWhy}" : string.IsNullOrEmpty(reason) ? "重新分派" : reason;
                // 2.22.8 K5 (FIXPLAN-1218 8C-5, <IncidentFixes covertenure>): a cover's hand-over (Boarding, Extract) is always
                // written, so the holders a player had in a minute can be counted from the log.
                bool cover = Fixes.IncidentCoverTenure.On && offer.Key.Kind is WorkKind.Boarding or WorkKind.Extract;
                Journal.Note(Journal.Handover, $"{lease.Label}：{old.Bot?.Name ?? "?"} → {bot.Name}｜原因：{cause}｜空窗 {gap:0} 秒", always: cover);
                End(old, LeaseEnd.Relieved, $"交給 {bot.Name}", silent: true);
            }
            epochs.TryGetValue(offer.Key, out int epoch);
            lease.Epoch = epochs[offer.Key] = epoch + 1;
            lease.Id = ++lastId;
            Add(lease);
            MirrorBegin(lease, now);
            if (objective != null) { Executor.Bind(lease, objective); }
            string how = drafted ? "（規則：沒人肯，指派）" : parked != null ? $"（原本在 {parked.Label} → 暫停）" : "";
            if (before == null || how.Length > 0) { Journal.Lease(lease, Journal.VerbGranted, lease.Reason + how); }
            var spec = Executor.Spec(offer.Key.Kind);
            if (spec.OnGrant != null)
            {
                var kind = offer.Key.Kind;
                // The reservation may change while the grant waits for Apply or the previous holder's release.
                // Only the exact lease still in the table may start or be handed back, even on a same-bot regrant.
                void ApplyGrant()
                {
                    if (!lease.Live) { return; }
                    bool reserved = Facts.Reserved(bot);
                    if (!lease.Live || Holder(lease.Key) != lease) { return; }
                    if (reserved)
                    {
                        End(lease, LeaseEnd.Released, "其他模組已保留船員", silent: false, EndCause.Handed);
                        return;
                    }
                    spec.OnGrant(lease);
                }
                if (before == null || offer.Class <= WorkClass.Ship) { WorkBoard.Queue(bot, kind, ApplyGrant); }
                else { WorkBoard.Queue(before, kind, () => WorkBoard.Queue(bot, kind, ApplyGrant)); }
            }
            if (WorkFeed.TryGet(offer.Key, out var entry) && entry.State == FeedState.Open) { entry.State = FeedState.Leased; }
            WorkBoard.Rerank(bot);
            return lease;
        }

        /// <summary>
        /// Self-check 派工 (a) (2.22.9, §10.3): null when every live lease of a board-solved kind was made by the solve; else
        /// the failure line naming the first few that an owner's Request or Draft made. Owner-solved kinds (the kept restore
        /// paths until 2.22.10, and the kinds whose owner is the solver) ask by Request by design and are not counted here.
        /// </summary>
        internal static string OriginCheck()
        {
            int bad = 0;
            string first = null;
            foreach (var lease in all)
            {
                if (lease?.Bot == null || lease.Solved || Executor.Spec(lease.Kind).Solver != KindSolver.Board) { continue; }
                bad++;
                if (bad <= 3) { first = (first == null ? "" : first + "、") + $"{lease.Label}（{lease.Bot.Name}）"; }
            }
            return bad == 0 ? null : $"[CWP 工作板] 派工：工作板以外挑人 {bad} 件（工作板決定的工作卻由功能自己要租約：{first}）";
        }

        /// <summary>A room by its entity id (null: none or not a room).</summary>
        internal static Hull HullOf(int id) => id > 0 && id <= ushort.MaxValue ? Entity.FindEntityByID((ushort)id) as Hull : null;

        /// <summary>A decline's reason in words (Traditional Chinese).</summary>
        internal static string ReasonWords(DeclineReason reason) => reason switch
        {
            DeclineReason.Danger => "那裡有危險",
            DeclineReason.Unfit => "受傷了",
            DeclineReason.Exhausted => "太累了",
            DeclineReason.Shaken => "嚇壞了",
            DeclineReason.Distrust => "信不過那邊的人",
            DeclineReason.NotMyTrade => "不是我的專長，有更適合的人",
            DeclineReason.Rule => "規則不允許",
            _ => "沒說原因",
        };
    }
}
