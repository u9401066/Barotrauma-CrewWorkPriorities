// contract 2.22.1 (base commit). Owner after fan-out: P2 player requests (fills both Check bodies; registered in
// Outcomes.Invariants.cs by the base). Read-only, once a second; each case prints once per key per round.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The players' requests' invariants: I11 (every request answered) and I12 (no bot takes a player's thing).</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// I11 有求必應 (SPEC §10): every parsed request got a reply within 3 s, and within 120 s a bot holds its Deliver
        /// lease, it was delivered, or the reply said why not. One red line per request and case.
        /// </summary>
        private sealed class RequestAnsweredMonitor : InvariantMonitor
        {
            /// <summary>Seconds a request may wait for its first answer.</summary>
            private const double ReplyWithin = 3.0;
            /// <summary>Seconds a request may go without a lease, a delivery or a reason.</summary>
            private const double ServedWithin = 120.0;

            /// <summary>"I11".</summary>
            public override string Id => "I11";

            /// <summary>"有求必應".</summary>
            public override string Words => "有求必應";

            /// <summary>Looks at every request of the round; returns how many.</summary>
            public override int Check(double now, List<Violation> into)
            {
                if (!Fixes.Requests.On) { return 0; }
                int looked = 0;
                foreach (var r in PlayerRequests.Requests())
                {
                    looked++;
                    double age = r.ReplyDelay(now);
                    if (age > ReplyWithin)
                    {
                        string delay = !double.IsNaN(r.RepliedAt) ? $"{age:0} 秒才回覆"
                            : !double.IsNaN(r.WithdrawnAt) ? $"撤回前 {age:0} 秒沒有回覆" : $"{age:0} 秒了還沒回覆";
                        into.Add(new Violation(Id, $"{r.Serial}:回覆", $"I11 #{r.Serial} {r.Player} 要 {r.Words}：{delay}",
                            WorkClass.Support, Audit.Mechanism.Request));
                    }
                    if (!r.Closed && now - r.AskedAt > ServedWithin && !r.Held && r.Delivered == 0 && !r.Reasoned)
                    {
                        into.Add(new Violation(Id, $"{r.Serial}:沒人接", $"I11 #{r.Serial} {r.Player} 要 {r.Words}：{now - r.AskedAt:0} 秒沒人接、沒送到、也沒說原因（工作板上 {r.Loads} 件）",
                            WorkClass.Support, Audit.Mechanism.Request));
                    }
                }
                return looked;
            }
        }

        /// <summary>
        /// I12 不拿玩家的東西 (SPEC §10): a managed bot picked up an item the take gate refused at that moment (a player's, one a
        /// player has open, moved or made within playerhold, a resident's, the decon bin's), from the pick-up record
        /// (PlayerRequests.PickPrefix on Inventory.PutItem), only while its home job (a Deliver or Restock lease) is the
        /// objective running. One red line per bot and item, naming what the bot was doing.
        /// </summary>
        private sealed class PlayerThingsMonitor : InvariantMonitor
        {
            /// <summary>"I12".</summary>
            public override string Id => "I12";

            /// <summary>"不拿玩家的東西".</summary>
            public override string Words => "不拿玩家的東西";

            /// <summary>Reads the refused pick-ups since the last check; returns how many.</summary>
            public override int Check(double now, List<Violation> into)
            {
                var refused = PlayerRequests.TakeRefusedPickUps();
                foreach (var g in refused)
                {
                    into.Add(new Violation(Id, $"{g.Bot?.ID}:{g.ItemId}", $"I12 {g.Bot?.Name} 拿了 {g.Item}：{PlayerFirstRule.Words(g.Verdict)}（{g.Mechanism}）",
                        WorkClass.Support, g.Mechanism));
                }
                return refused.Count;
            }
        }
    }
}
