// 2.22.0 P3: invariant I5 on CWP's device writes (design §1.3, §3.4), once a second and read-only; also the writes' journal
// line "[CWP 裝置]" (Actuate is on the crew layer, below the journal).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The I5 monitor (不和玩家搶) on every write CWP made to a device (Actuate).</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// I5 不和玩家搶: a write CWP made to a device (Actuate.Wrote) while a human player was using it, or within
        /// PlayerTouch.Window seconds of a player's touch without a line said first. One red line per mechanism and device
        /// per round, naming the mechanism that wrote. Every new write is also one journal line "[CWP 裝置] …" (Verbose: kept
        /// for cwp_board log, printed with &lt;Board log="all"&gt;), once per device while what is written and why stay the same.
        /// </summary>
        private sealed class PlayerFirstMonitor : InvariantMonitor
        {
            /// <summary>The same write (device, mechanism, why) is journaled again after this many seconds.</summary>
            private const double JournalAgain = 30.0;

            /// <summary>The last write already read (its Seq).</summary>
            private long lastSeq;
            /// <summary>This second's new writes (scratch, reused).</summary>
            private readonly List<ActuateWrite> fresh = new List<ActuateWrite>();
            /// <summary>Per device id: the last journaled write's words and when.</summary>
            private readonly Dictionary<int, (string Words, double At)> journaled = new Dictionary<int, (string, double)>();

            /// <summary>"I5".</summary>
            public override string Id => "I5";

            /// <summary>"不和玩家搶".</summary>
            public override string Words => "不和玩家搶";

            /// <summary>Reads the writes made since the last check; returns how many.</summary>
            public override int Check(double now, List<Violation> into)
            {
                long total = Actuate.Total;
                if (total < lastSeq) { lastSeq = 0; }
                if (total == lastSeq) { return 0; }
                fresh.Clear();
                Actuate.Read(lastSeq, fresh);
                long missed = total - lastSeq - fresh.Count;
                lastSeq = total;
                foreach (var w in fresh)
                {
                    if (w.Item == null) { continue; }
                    string device = w.Item.Name;
                    string player = w.Player?.Name ?? "玩家";
                    Note(w, device, now);
                    if (w.PlayerAt)
                    {
                        into.Add(new Violation(Id, $"{w.Mechanism}:{w.Item.ID}:在用", $"I5 {device}：{player} 正在用，{w.Mechanism} 還是寫入了（{w.Why}）", WorkClass.Ship, w.Mechanism));
                    }
                    else if (w.PlayerSince <= PlayerTouch.Window && !w.Said)
                    {
                        into.Add(new Violation(Id, $"{w.Mechanism}:{w.Item.ID}:沒說", $"I5 {device}：{player} {w.PlayerSince:0} 秒前動過，{w.Mechanism} 沒先說就改了（{w.Why}）", WorkClass.Ship, w.Mechanism));
                    }
                }
                if (missed > 0) { Journal.Verbose("裝置", $"一秒內寫入太多，{missed} 筆沒看到（只留最後 {Actuate.Keep} 筆）"); }
                return fresh.Count;
            }

            /// <summary>Round start: forgets the last write read and the journaled ones.</summary>
            public override void Reset()
            {
                lastSeq = 0;
                fresh.Clear();
                journaled.Clear();
            }

            /// <summary>The write's journal line, unless the same was journaled for the device within <see cref="JournalAgain"/> s.</summary>
            private void Note(in ActuateWrite w, string device, double now)
            {
                string words = $"{w.Mechanism}｜{w.Why}";
                if (journaled.TryGetValue(w.Item.ID, out var last) && last.Words == words && now - last.At < JournalAgain) { return; }
                journaled[w.Item.ID] = (words, now);
                string touch = w.PlayerAt ? $"｜{w.Player?.Name ?? "玩家"} 正在用"
                    : w.PlayerSince <= PlayerTouch.Window ? $"｜{w.Player?.Name ?? "玩家"} {w.PlayerSince:0} 秒前動過" : "";
                Journal.Verbose("裝置", $"{w.Mechanism} 寫入 {device}：{w.Why}{(w.Said ? "（先說了）" : "")}{touch}");
            }
        }
    }
}
