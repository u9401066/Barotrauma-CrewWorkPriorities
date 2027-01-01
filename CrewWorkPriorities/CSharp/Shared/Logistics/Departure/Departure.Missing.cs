// 2.22.10 K3 (SPEC-2.22.10 §3.3 "The missing line", §9, §10, A-10.4): who of the crew is not back, with one reason each in a
// fixed order: downed, still on the way (its walk aboard is running, or it was called a moment ago: review departure-5, audit
// departure-4 and reasons-3), hurt, under a player's order, can't get there or too dangerous (the recall job's end or its
// appraisal; audit reasons-1), saving someone (a Life lease, a rescue within its grace), busy (a Ship lease, station work within
// its grace or the crew's own sortie; audit departure-4, reasons-4, reasons-5), else unknown (self-check 出港 (a): a bot whose
// walk aboard was found and that has no order should be back).
// Players are named (counted) but never recalled; a player has no reason word unless downed or hurt. Said once per recall
// when the recall wait runs out (departure.missing) and once per undock when the sub leaves with crew outside (departure.left,
// names only when no departure ran: nobody was recalled); the
// journal has the zh-TW reasons with their detail. The round line and RESULT fields are read by App (Outcomes).
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Globalization;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The departure's missing and left-behind lines, its round counts and its self-check (2.22.10 §3.3, §10).</summary>
    internal static partial class Departure
    {
        /// <summary>At most this many crew members are named on a spoken line (the rest are "等 n 人").</summary>
        private const int SpokenNames = 4;
        /// <summary>The missing line and the left-behind line were said in this recall.</summary>
        private static ref bool missingSaid => ref Mine.missingSaid;
        private static ref bool leftSaid => ref Mine.leftSaid;
        /// <summary>The round's counts: back aboard after a recall, named missing, by reason, outside at the undock.</summary>
        private static ref int back => ref Mine.back;
        private static ref int missing => ref Mine.missing;
        private static ref int downed => ref Mine.downed;
        private static ref int hurt => ref Mine.hurt;
        private static ref int ordered => ref Mine.ordered;
        private static ref int unreachable => ref Mine.unreachable;
        private static ref int danger => ref Mine.danger;
        private static ref int saving => ref Mine.saving;
        private static ref int busy => ref Mine.busy;
        private static ref int onTheWay => ref Mine.onTheWay;
        private static ref int players => ref Mine.players;
        private static ref int unknown => ref Mine.unknown;
        private static ref int left => ref Mine.left;
        /// <summary>2.22.10 audit (reasons-3): this long (s) after the recall's start an ungranted bot reads 還在路上 (the board's next solves grant it).</summary>
        private const double JustCalled = 5.0;
        /// <summary>Self-check 出港 (a): a reachable bot with no order named 不明 (0: it held).</summary>
        private static ref int unknownReachable => ref Mine.unknownReachable;
        /// <summary>Scratch builders of the lines (reused; the lines are built once per recall).</summary>
        private static StringBuilder logged => Mine.logged;
        private static StringBuilder spoken => Mine.spoken;

        /// <summary>A new recall: its lines are not said yet.</summary>
        private static void NewRecall() => missingSaid = leftSaid = false;

        /// <summary>Docked (again): the left-behind line may be said once for the next undock.</summary>
        private static void NewDock() => leftSaid = false;

        /// <summary>One crew member of this recall came back aboard.</summary>
        private static void NoteBack(Character c)
        {
            back++;
            Log.Detail(LogArea.Home, $"[CWP 出港] {c.Name} 回船了");
        }

        /// <summary>The recall wait ran out (Recalling → Missing): one problem line and the radio name who is not back and why.</summary>
        private static void SayMissing(double now)
        {
            DropGone();
            if (missingSaid || outside.Count == 0) { return; }
            missingSaid = true;
            BuildNames(now, count: true, reasons: true);
            Log.Problem(LogArea.Home, $"[CWP 出港] 沒回船（{now - recallAt:0} 秒）：{logged}", Color.Orange);
            Speech.Say(Speaker(), Talk.Alert, Topic.Readiness, Lines.Get("departure.missing", "還沒回船：[list]。", ("list", spoken.ToString())), "cwprecallmissing", 60f, crew: true);
        }

        /// <summary>
        /// The sub left with crew outside: one problem line and the radio name who stayed, at which port (once per undock).
        /// <paramref name="recalled"/>: a recall ran (each name with its reason, counted unless the missing line did); false:
        /// no departure ran (names only, not counted as missing: nobody was asked to come back).
        /// </summary>
        private static void SayLeft(bool recalled)
        {
            // 2.22.10 audit (crash-2): the last docked scan is up to 1 s old: who was removed or died since is not named or counted.
            DropGone();
            if (leftSaid || outside.Count == 0) { return; }
            leftSaid = true;
            left += outside.Count;
            BuildNames(GameClock.Now, count: recalled && !missingSaid, reasons: recalled);
            Log.Problem(LogArea.Home, $"[CWP 出港] 離港時還在外面（{portName}）：{logged}", Color.Orange);
            Speech.Say(Speaker(), Talk.Alert, Topic.Readiness,
                Lines.Get("departure.left", "已經離港，[list]還在[place]。", ("list", spoken.ToString()), ("place", portName)), "cwprecallleft", 60f, crew: true);
        }

        /// <summary>Who says the departure's lines: the captain, else anyone aboard who can speak.</summary>
        private static Character Speaker() => Speech.Anyone(c => Speech.IsJob(c, "captain"));

        /// <summary>
        /// The names of the crew outside with their reasons: the journal's (every one, zh-TW, with the detail) into
        /// <see cref="logged"/>, the radio's (the first <see cref="SpokenNames"/>, the speech language) into <see cref="spoken"/>;
        /// <paramref name="count"/>: each one counted for the round line; <paramref name="reasons"/>: false names only.
        /// </summary>
        private static void BuildNames(double now, bool count, bool reasons)
        {
            logged.Clear();
            spoken.Clear();
            for (int i = 0; i < outside.Count; i++)
            {
                var c = outside[i];
                string detail = "";
                var why = reasons ? ReasonOf(c, now, out detail) : WhyId.None;
                if (count) { Count(c, why, detail); }
                if (i > 0) { logged.Append('、'); }
                logged.Append(c.Name);
                if (why != WhyId.None)
                {
                    logged.Append('（').Append(Lines.GetIn("Traditional Chinese", WhyWords.PersonId(why), WhyWords.Person(why)));
                    if (detail.Length > 0) { logged.Append('：').Append(detail); }
                    logged.Append('）');
                }
                // 2.25.1: a player who isn't in the port is named with where he is.
                var place = why == WhyId.None ? Elsewhere(c) : "";
                if (!place.IsEmpty) { logged.Append('（').Append(place.Zh).Append('）'); }
                if (i >= SpokenNames) { continue; }
                string words = why == WhyId.None ? place.Said : WhyWords.Person(why);
                string item = words.Length == 0 ? c.Name : Lines.Get("departure.who", "[name]（[why]）", ("name", c.Name), ("why", words));
                string joined = i == 0 ? item : Lines.Get("board.list", "[a]、[b]", ("a", spoken.ToString()), ("b", item));
                spoken.Clear().Append(joined);
            }
            if (outside.Count > SpokenNames)
            {
                string all = Lines.Get("departure.more", "[list]等 [n] 人", ("list", spoken.ToString()),
                    ("n", outside.Count.ToString(CultureInfo.InvariantCulture)), ("more", (outside.Count - SpokenNames).ToString(CultureInfo.InvariantCulture)));
                spoken.Clear().Append(all);
            }
        }

        /// <summary>
        /// One crew member's reason for not being back (APPROX A-10.4, the first that holds): downed; on the way (its recall
        /// lease is live, or the recall started less than <see cref="JustCalled"/> s ago and the bot is not granted yet: a long
        /// walk or a solve still to come is not a fault); hurt; under a player's order; no way (this recall's walk aboard ended
        /// unreachable, failed or stalled, or the appraisal found no way; too dangerous when the appraisal's words say so);
        /// saving someone (a Life lease, buddy aid, or a rescue or oxygen swap still within <see cref="CriticalGrace"/>); busy
        /// (a Ship lease, station work within the grace, or the crew's own sortie); else unknown. A player has none unless
        /// downed or hurt. <paramref name="detail"/>: the zh-TW detail for the journal ("" : none).
        /// </summary>
        private static WhyId ReasonOf(Character c, double now, out string detail)
        {
            detail = "";
            // Do not reveal injuries or an exact position from a lost contact.
            if (!c.IsPlayer && !CanWalkBack(c))
            {
                return Ordered(c) ? WhyId.Ordered : OnSortie(c) ? WhyId.Busy : WhyId.Unreachable;
            }
            if (c.IsPlayer && !Contact(c)) { return WhyId.None; }
            if (Players.Helpless(c) || c.IsUnconscious) { return WhyId.Downed; }
            var lease = Leases.Of(c);
            bool hasJob = recallJobs.TryGetValue(c, out var job);
            // Review departure-5, audit departure-4: still walking under its recall job is on the way, also when hurt.
            if (lease != null && hasJob && lease.Key.Equals(job.Offer.Key)) { return WhyId.OnTheWay; }
            if (MedicalKnowledge.NeedsCare(c)) { return WhyId.Hurt; }
            if (c.IsPlayer) { return WhyId.None; }
            if (Ordered(c)) { return WhyId.Ordered; }
            if (LifeJob(c, (c.AIController as HumanAIController)?.ObjectiveManager, out string stayId, out _) != null &&
                stayId is "departure.stay.rescue" or "departure.stay.oxygen") { return WhyId.Saving; }
            if (recallEnds.TryGetValue(c, out var end) && end.Cause is EndCause.Unreachable or EndCause.Failed or EndCause.Stalled)
            {
                detail = end.Why ?? "";
                return WhyId.Unreachable;
            }
            if (noWay.TryGetValue(c, out string block))
            {
                detail = block ?? "";
                // Audit reasons-1: a walk refused as too risky is not "can't get there" (the appraisal's risk words, WhyOfWords).
                return WorkBoard.WhyOfWords(block) == WhyId.Danger ? WhyId.Danger : WhyId.Unreachable;
            }
            bool stayingNow = staying.TryGetValue(c, out var stay) && now - recallAt < CriticalGrace;
            if (lease != null && lease.Class == WorkClass.Life) { return WhyId.Saving; }
            // Audit departure-4, reasons-4, reasons-5: Ship work that outranks the walk, station work in its grace, an own sortie.
            if (lease != null && lease.Class == WorkClass.Ship)
            {
                detail = lease.Label ?? "";
                return WhyId.Busy;
            }
            if (stayingNow && !stay.Rescue)
            {
                detail = stay.What ?? "";
                return WhyId.Busy;
            }
            if (OnSortie(c))
            {
                detail = "自己出擊支援";
                return WhyId.Busy;
            }
            // Audit reasons-3: called a moment ago, not granted yet (the board's next solves grant it).
            if (hasJob && !walking.ContainsKey(c) && now - recallAt < JustCalled) { return WhyId.OnTheWay; }
            // Unknown: what the roster says of the bot for its recall job, for the journal (null: it was free).
            if (hasJob) { detail = Roster.WhyNot(c, RecallNeed(job.Offer)) ?? ""; }
            return WhyId.Other;
        }

        /// <summary>
        /// Counts one named crew member for the round line; an unknown reason for a bot whose walk aboard the appraisal found is
        /// self-check 出港 (a) (2.22.10 audit reasons-3: one never appraised is counted 不明 but is no self-check failure).
        /// </summary>
        private static void Count(Character c, WhyId why, string detail)
        {
            missing++;
            switch (why)
            {
                case WhyId.Downed: downed++; break;
                case WhyId.Hurt: hurt++; break;
                case WhyId.Ordered: ordered++; break;
                case WhyId.Unreachable: unreachable++; break;
                case WhyId.Danger: danger++; break;
                case WhyId.Saving: saving++; break;
                case WhyId.Busy: busy++; break;
                case WhyId.OnTheWay: onTheWay++; break;
                // Audit reasons-6: a player is named, never recalled: counted as a player, so the buckets add up.
                case WhyId.None: players++; break;
                case WhyId.Other:
                    unknown++;
                    string tail = detail.Length > 0 ? $"：{detail}" : "";
                    if (reachable.Contains(c))
                    {
                        unknownReachable++;
                        Log.Problem(LogArea.Home, $"[CWP 自檢] 出港 (a)：{c.Name} 走得到、沒有命令，卻沒回船（原因不明{tail}）");
                    }
                    else { Log.Detail(LogArea.Home, $"[CWP 出港] {c.Name} 沒回船，原因不明（這次召回還沒算過它的路{tail}）"); }
                    break;
            }
        }

        /// <summary>The round line (§10.2).</summary>
        internal static string RoundLine() =>
            $"出港：召回 {recalls} 次、回船 {back} 人、沒回 {missing} 人（倒下 {downed}、受傷 {hurt}、命令 {ordered}、走不到 {unreachable}、太危險 {danger}、" +
            $"在救人 {saving}、在忙 {busy}、在路上 {onTheWay}、玩家 {players}、不明 {unknown}）、離港時在外面 {left} 人";

        /// <summary>RESULT recalls: recalls this round.</summary>
        internal static int Recalls => recalls;
        /// <summary>RESULT recall_back: crew members back aboard after a recall.</summary>
        internal static int RecallBack => back;
        /// <summary>RESULT recall_missing: crew members named not back.</summary>
        internal static int RecallMissing => missing;
        /// <summary>RESULT recall_left: crew members outside when the sub left.</summary>
        internal static int RecallLeft => left;
        /// <summary>RESULT recall_unknown: named not back for no known reason.</summary>
        internal static int RecallUnknown => unknown;

        /// <summary>
        /// The 出港 self-check (§10.3; null: it holds): (a) no reachable bot without an order named 不明, (b) no recall grant to
        /// a player or a bot under orders, (c) Ready only while a player holds the helm. (d) is the machine's own timeout check.
        /// </summary>
        internal static string SelfCheckProblem()
        {
            if (unknownReachable == 0 && grantedOrdered == 0 && readyWithoutHelm == 0) { return null; }
            return $"出港：(a) 原因不明 {unknownReachable} 人、(b) 叫了玩家或照命令的人 {grantedOrdered} 次、(c) 駕駛台沒人仍待命 {readyWithoutHelm} 秒";
        }
    }
}
