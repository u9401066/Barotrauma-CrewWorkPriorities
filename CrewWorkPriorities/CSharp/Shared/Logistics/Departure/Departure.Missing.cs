// 2.22.10 K3 (SPEC-2.22.10 §3.3 "The missing line", §9, §10, A-10.4): who of the crew is not back, with one reason each in a
// fixed order: downed, hurt, under a player's order, can't get there (the recall job's end or its appraisal), saving someone
// (a Life lease or life-critical work within its grace), still on the way (its walk aboard is running: review departure-5),
// else unknown (self-check 出港 (a): a reachable bot with no order should be back).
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
        private static bool missingSaid, leftSaid;
        /// <summary>The round's counts: back aboard after a recall, named missing, by reason, outside at the undock.</summary>
        private static int back, missing, downed, hurt, ordered, unreachable, saving, onTheWay, unknown, left;
        /// <summary>Self-check 出港 (a): a reachable bot with no order named 不明 (0: it held).</summary>
        private static int unknownReachable;
        /// <summary>Scratch builders of the lines (reused; the lines are built once per recall).</summary>
        private static readonly StringBuilder logged = new StringBuilder(), spoken = new StringBuilder();

        /// <summary>A new recall: its lines are not said yet.</summary>
        private static void NewRecall() => missingSaid = leftSaid = false;

        /// <summary>Docked (again): the left-behind line may be said once for the next undock.</summary>
        private static void NewDock() => leftSaid = false;

        /// <summary>Round start: the counts and the self-check.</summary>
        private static void ResetMissing()
        {
            missingSaid = leftSaid = false;
            back = missing = downed = hurt = ordered = unreachable = saving = onTheWay = unknown = left = 0;
            unknownReachable = 0;
            grantedOrdered = 0;
        }

        /// <summary>One crew member of this recall came back aboard.</summary>
        private static void NoteBack(Character c)
        {
            back++;
            Log.Detail(LogArea.Home, $"[CWP 出港] {c.Name} 回船了");
        }

        /// <summary>The recall wait ran out (Recalling → Missing): one problem line and the radio name who is not back and why.</summary>
        private static void SayMissing(double now)
        {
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
            if (leftSaid || outside.Count == 0) { return; }
            leftSaid = true;
            left += outside.Count;
            BuildNames(Timing.TotalTime, count: recalled && !missingSaid, reasons: recalled);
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
                if (i >= SpokenNames) { continue; }
                string item = why == WhyId.None ? c.Name : Lines.Get("departure.who", "[name]（[why]）", ("name", c.Name), ("why", WhyWords.Person(why)));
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
        /// One crew member's reason for not being back (APPROX A-10.4, the first that holds): downed, hurt, under a player's order,
        /// no way (this recall's walk aboard ended unreachable, failed or stalled, or the appraisal found no way), saving someone
        /// (a Life lease, buddy aid, or life-critical work still within <see cref="CriticalGrace"/>), on the way (its recall
        /// lease is live: a long walk is not a fault), else unknown; a player has none unless downed or hurt.
        /// <paramref name="detail"/>: the zh-TW detail for the journal ("" : none).
        /// </summary>
        private static WhyId ReasonOf(Character c, double now, out string detail)
        {
            detail = "";
            if (c.IsIncapacitated || c.IsUnconscious) { return WhyId.Downed; }
            if (MedicalKnowledge.NeedsCare(c)) { return WhyId.Hurt; }
            if (c.IsPlayer) { return WhyId.None; }
            if (Ordered(c)) { return WhyId.Ordered; }
            if (recallEnds.TryGetValue(c, out var end) && end.Cause is EndCause.Unreachable or EndCause.Failed or EndCause.Stalled)
            {
                detail = end.Why ?? "";
                return WhyId.Unreachable;
            }
            if (noWay.TryGetValue(c, out string block))
            {
                detail = block ?? "";
                return WhyId.Unreachable;
            }
            var lease = Leases.Of(c);
            if ((lease != null && lease.Class == WorkClass.Life) || (staying.Contains(c) && now - recallAt < CriticalGrace) || BuddyAid.IsHelping(c)) { return WhyId.Saving; }
            // Review departure-5: still walking under its recall job (a big outpost, a put-away first) is on the way, not unknown.
            if (lease != null && recallJobs.TryGetValue(c, out var mine) && lease.Key.Equals(mine.Offer.Key)) { return WhyId.OnTheWay; }
            // Unknown: what the roster says of the bot for its recall job, for the journal (null: it was free).
            if (recallJobs.TryGetValue(c, out var job)) { detail = Roster.WhyNot(c, FreeNeed.For(job.Offer)) ?? ""; }
            return WhyId.Other;
        }

        /// <summary>Counts one named crew member for the round line; an unknown reason for a bot is self-check 出港 (a).</summary>
        private static void Count(Character c, WhyId why, string detail)
        {
            missing++;
            switch (why)
            {
                case WhyId.Downed: downed++; break;
                case WhyId.Hurt: hurt++; break;
                case WhyId.Ordered: ordered++; break;
                case WhyId.Unreachable: unreachable++; break;
                case WhyId.Saving: saving++; break;
                case WhyId.OnTheWay: onTheWay++; break;
                case WhyId.Other:
                    unknown++;
                    unknownReachable++;
                    Log.Problem(LogArea.Home, $"[CWP 自檢] 出港 (a)：{c.Name} 走得到、沒有命令，卻沒回船（原因不明{(detail.Length > 0 ? $"：{detail}" : "")}）");
                    break;
            }
        }

        /// <summary>The round line (§10.2).</summary>
        internal static string RoundLine() =>
            $"出港：召回 {recalls} 次、回船 {back} 人、沒回 {missing} 人（倒下 {downed}、受傷 {hurt}、命令 {ordered}、走不到 {unreachable}、在救人 {saving}、在路上 {onTheWay}、不明 {unknown}）、離港時在外面 {left} 人";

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
