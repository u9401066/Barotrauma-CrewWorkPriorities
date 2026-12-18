// 2.22.5 K2 (SPEC-2.22.5 §3.2, §10.1): the checklists' lines. A change of a list's machine is a journal line (Tracked, tag
// 狀態, Board detail); the lines the user reads are these, under 收尾 in the Damage area (Combat for an enemy vessel):
//   start   Key      "[CWP 收尾] 破洞 機艙：等事故穩定 → 收尾中（清單：門 3、巡查 2、潛水衣 5｜回報：焊槍燃料、電力）"
//   hold    Detail   "[CWP 收尾] 破洞 機艙：收尾中 → 等事故穩定（事故又起）"
//   overdue Detail   "[CWP 收尾] 破洞 機艙 逾時（600 秒）：門 1/3（還有水：12%）"
//   done    Key      "[CWP 收尾] 破洞 機艙 → 門 3/3、巡查 2/2、潛水衣 5/5 → 完成（用時 84 秒）｜回報：焊槍燃料 2/6"
//   give up Problem  "[CWP 收尾] 火災 廚房 逾時放棄：門 1/2（還有水：12%）"
// A completion also goes to the journal and to SayDone (the merged radio line, the feature's); a give-up says nothing on the radio.
using Barotrauma;
using System;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The checklists' lines and counts.</summary>
    internal static partial class RecoveryBook
    {
        /// <summary>An incident in words for the lines ("破洞 機艙", "敵船 Typhon").</summary>
        private static string WhoOf(IncidentKind kind, int key)
        {
            if (kind == IncidentKind.EnemyVessel)
            {
                var sub = Entity.FindEntityByID((ushort)key) as Submarine;
                return $"{IncidentMachine.EnemyVesselName} {sub?.Info?.Name ?? key.ToString()}";
            }
            string room = IncidentBook.Who(kind, key);
            if (string.IsNullOrEmpty(room)) { room = (Entity.FindEntityByID((ushort)key) as Hull)?.DisplayName.Value ?? key.ToString(); }
            return $"{(kind == IncidentKind.Fire ? IncidentMachine.FireName : IncidentMachine.BreachName)} {room}";
        }

        /// <summary>The area of a list's lines: Combat for an enemy vessel, Damage otherwise.</summary>
        private static LogArea Area(Checklist list) => list.Kind == IncidentKind.EnemyVessel ? LogArea.Combat : LogArea.Damage;

        /// <summary>Why an event happened, for the machine's journal line (null: none this second).</summary>
        private static string EventWhy(RecoveryEvent? ev, in RecoverySignals s)
        {
            if (!ev.HasValue) { return null; }
            switch (ev.Value)
            {
                case RecoveryEvent.Ready: return "事故穩定、船上安靜";
                case RecoveryEvent.AllDone: return "全部完成";
                case RecoveryEvent.Hold: return HoldWhy(s);
                default: return "事故的開關關了";
            }
        }

        /// <summary>Why a list went back to waiting.</summary>
        private static string HoldWhy(in RecoverySignals s) => s.Relapsed ? "事故又起" : "船上不安靜";

        /// <summary>The lines and counts of one change of a list's machine.</summary>
        private static void Changed(Checklist list, RecoveryState from, RecoveryState to, bool timedOut, double now)
        {
            Budget(list, from, to, now);
            var area = Area(list);
            if (from == RecoveryState.Armed && to == RecoveryState.Running)
            {
                bool first = double.IsNaN(list.FirstRun);
                if (first) { list.FirstRun = now; }
                string text = $"[CWP 收尾] {list.Who}：等事故穩定 → 收尾中（{(first ? "" : "再開始；")}清單：{Summary(list, ItemClass.Gate, false)}{Reports(list, true)}）";
                if (first) { Log.Key(area, text); }
                else { Log.Detail(area, text); }
                return;
            }
            if (to == RecoveryState.Armed)
            {
                Log.Detail(area, $"[CWP 收尾] {list.Who}：{(from == RecoveryState.Overdue ? "逾時" : "收尾中")} → 等事故穩定（{HoldWhy(list.Signals)}）");
                return;
            }
            if (to == RecoveryState.Overdue)
            {
                // 2.22.5 review (recovery-4): one stuck list is counted once, however often a Hold sends it back.
                if (!list.CountedOverdue)
                {
                    list.CountedOverdue = true;
                    Overdue++;
                    NoteStuck(list);
                }
                Log.Detail(area, $"[CWP 收尾] {list.Who} 逾時（{machineDeadline:0} 秒）：{Summary(list, ItemClass.Gate, true)}");
                return;
            }
            if (to == RecoveryState.Complete)
            {
                Completed++;
                double took = double.IsNaN(list.FirstRun) ? 0.0 : now - list.FirstRun;
                string text = $"{list.Who} → {Summary(list, ItemClass.Gate, false)} → 完成（用時 {took:0} 秒）{Reports(list, false)}";
                Log.Key(area, $"[CWP 收尾] {text}", Microsoft.Xna.Framework.Color.LightGreen);
                Journal.Note("收尾", text);
                Audit.Count("收尾", "完成");
                SayDone?.Invoke(IncidentBook.SpeechKey(list.Kind, list.Key));
                return;
            }
            if (to == RecoveryState.Retired && from == RecoveryState.Overdue && timedOut)
            {
                GaveUp++;
                NoteStuck(list);
                Log.Problem(area, $"[CWP 收尾] {list.Who} 逾時放棄：{Summary(list, ItemClass.Gate, true)}");
                Audit.Count("收尾", "逾時放棄");
                return;
            }
            if (to == RecoveryState.Retired && from != RecoveryState.Complete)
            {
                Log.Detail(area, $"[CWP 收尾] {list.Who}：取消（{(list.Signals.Gone ? "事故的開關關了" : "結束")}）");
            }
        }

        /// <summary>
        /// 2.22.5 review (recovery-4): the deadline is one budget of work across Holds. A Hold banks the stint's seconds; back
        /// to Running, the run's clock is set back by what was banked (past the deadline it goes Overdue at the next step), and
        /// Overdue's clock by what was already worked past the deadline, so a list whose ship keeps flapping into combat still
        /// gives up after recoverydeadline + the grace of work. 2.22.5 recheck 2: never past the state's own timeout (Running
        /// at most the deadline, Overdue at most the grace), so the run times out at its next step and the I2 monitor, which
        /// may look in between, never sees it more than a second late.
        /// </summary>
        private static void Budget(Checklist list, RecoveryState from, RecoveryState to, double now)
        {
            bool working = from == RecoveryState.Running || from == RecoveryState.Overdue;
            if (working && to == RecoveryState.Armed && !double.IsNaN(list.WorkFrom))
            {
                list.Spent += now - list.WorkFrom;
                list.WorkFrom = double.NaN;
                return;
            }
            if (from == RecoveryState.Armed && to == RecoveryState.Running)
            {
                list.WorkFrom = now;
                if (list.Spent > 0) { machine.Backdate(list.Run, now - Math.Min(list.Spent, machineDeadline)); }
                return;
            }
            if (to == RecoveryState.Overdue && list.Spent > 0 && !double.IsNaN(list.WorkFrom))
            {
                double over = list.Spent + (now - list.WorkFrom) - machineDeadline;
                if (over > 0) { machine.Backdate(list.Run, now - Math.Min(over, Hysteresis.RecoveryOverdueGrace)); }
            }
        }

        /// <summary>
        /// 2.22.5 review (recovery-3): a relapse (the incident open again, or a new one of its kind on a hull of the list) is a
        /// new round of the same trouble: the gate items already Done are checked again (Pending; the probes re-ask the survey,
        /// the stow deadline and the brackets once the list runs again). Waived items stay waived (their reason still holds),
        /// except one Waived for a passing reason (2.22.5 recheck 3, r3a-2: a shortage, <see cref="ChecklistItem.Transient"/>).
        /// </summary>
        private static void Reopen(Checklist list)
        {
            foreach (var k in list.Items)
            {
                if (!shared.TryGetValue(k, out var s) || s.Item.Class != ItemClass.Gate) { continue; }
                if (s.Item.Status == ItemStatus.Done || (s.Item.Status == ItemStatus.Waived && s.Item.Transient)) { Retry(s, "事故又起，再確認"); }
            }
        }

        /// <summary>
        /// 2.22.5 recheck 4 (r4b-2): a Done gate item about the whole ship (Reload, Armour, Suits: subject 0). A fight that
        /// held the list (Hold) or another incident's new list may have used the loaders, the armour, the suits again since it
        /// was Done, so it is asked again at Ready and when a list newly takes it (Rebuild).
        /// </summary>
        private static bool ShipWideDone(SharedItem s, (RecoveryItemKind Kind, int Subject) k) =>
            k.Subject == 0 && s.Item.Class == ItemClass.Gate && s.Item.Status == ItemStatus.Done &&
            (k.Kind == RecoveryItemKind.Reload || k.Kind == RecoveryItemKind.Armour || k.Kind == RecoveryItemKind.Suits);

        /// <summary>A settled gate item is asked again (Pending, with <paramref name="why"/>; no longer a passing waive).</summary>
        private static void Retry(SharedItem s, string why)
        {
            s.Item.Status = ItemStatus.Pending;
            s.Item.Why = why;
            s.Item.Transient = false;
        }

        /// <summary>
        /// The items of one class by kind, in the kinds' order: "門 3/5" (settled of listed; a single counted item: its own
        /// have/want), "門 略過（開關關閉）" when every one is waived; <paramref name="whys"/>: an unfinished kind adds its first reason.
        /// </summary>
        private static string Summary(Checklist list, ItemClass cls, bool whys)
        {
            var sb = new StringBuilder();
            for (int kind = 0; kind < ItemKinds; kind++)
            {
                int n = 0, settled = 0, waived = 0, have = 0, want = 0;
                string why = null;
                foreach (var k in list.Items)
                {
                    if ((int)k.Kind != kind || !shared.TryGetValue(k, out var s) || s.Item.Class != cls) { continue; }
                    n++;
                    have += s.Item.Have;
                    want += s.Item.Want;
                    if (s.Item.Status == ItemStatus.Waived) { waived++; }
                    if (RecoveryItems.Settled(s.Item.Status)) { settled++; }
                    else if (why == null && !string.IsNullOrEmpty(s.Item.Why)) { why = s.Item.Why; }
                    if (waived == n && why == null && !string.IsNullOrEmpty(s.Item.Why)) { why = s.Item.Why; }
                }
                if (n == 0) { continue; }
                if (sb.Length > 0) { sb.Append('、'); }
                string words = RecoveryItems.Words((RecoveryItemKind)kind);
                if (waived == n) { sb.Append($"{words} 略過（{why ?? "不需要"}）"); continue; }
                sb.Append(n == 1 && want > 0 ? $"{words} {have}/{want}" : $"{words} {settled}/{n}");
                if (whys && settled < n && why != null) { sb.Append($"（{why}）"); }
            }
            return sb.Length > 0 ? sb.ToString() : "沒有要做的";
        }

        /// <summary>
        /// "｜回報：…": the report items (<paramref name="names"/>: their names, at the start; otherwise each one not Done with
        /// what its probe said, "焊槍燃料 2/6"); "" when none is left to report.
        /// </summary>
        private static string Reports(Checklist list, bool names)
        {
            var sb = new StringBuilder();
            foreach (var k in list.Items)
            {
                if (!shared.TryGetValue(k, out var s) || s.Item.Class != ItemClass.Report) { continue; }
                if (!names && RecoveryItems.Settled(s.Item.Status)) { continue; }
                sb.Append(sb.Length > 0 ? "、" : "｜回報：").Append(RecoveryItems.Words(k.Kind));
                if (!names && !string.IsNullOrEmpty(s.Item.Why)) { sb.Append(' ').Append(s.Item.Why); }
            }
            return sb.ToString();
        }

        /// <summary>The unfinished gate kinds of a list that went Overdue or gave up count toward <see cref="TopStuck"/>.</summary>
        private static void NoteStuck(Checklist list)
        {
            foreach (var k in list.Items)
            {
                if (shared.TryGetValue(k, out var s) && s.Item.Class == ItemClass.Gate && !RecoveryItems.Settled(s.Item.Status)) { stuck[(int)k.Kind]++; }
            }
            int top = -1;
            for (int i = 0; i < stuck.Length; i++)
            {
                if (stuck[i] > 0 && (top < 0 || stuck[i] > stuck[top])) { top = i; }
            }
            TopStuck = top < 0 ? "" : RecoveryItems.Words((RecoveryItemKind)top);
        }
    }
}
