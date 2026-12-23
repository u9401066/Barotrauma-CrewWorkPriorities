// 2.25.0 W3 (play 12-22: 49, 87, 55, 100 and 61 % idle by round, and nothing in the log to say why). Read only: it counts bot-seconds
// and names the reasons the board already has; it never finds work.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The crew's idle time, told apart: resting on purpose (a watch, standing by, a player's order, wounded, the home's rest), work
    /// existed and nobody took it (with the reason of the task this bot came nearest to), and nothing useful to do. One bot counts
    /// once per look: the purpose first, then the open work.
    /// </summary>
    internal static partial class IdleWatch
    {
        /// <summary>Game seconds between looks.</summary>
        private const double Every = 2.0;
        /// <summary>A task published less than this ago is about to be given, not left lying.</summary>
        private const double Fresh = 10.0;
        /// <summary>A bot idle this long beside open work is named, again only after <see cref="SaidFor"/>.</summary>
        private const double Long = 60.0, SaidFor = 300.0;
        /// <summary>The most different reasons kept (what comes after goes under "其他").</summary>
        private const int MaxWords = 64;

        /// <summary>Set by App/Wiring: why the bot stands idle on purpose (null: it doesn't).</summary>
        internal static Func<Character, string> OnPurpose = bot => null;

        private static ref double nextLook => ref Mine.nextLook;
        private static ref double lastLook => ref Mine.lastLook;
        /// <summary>Bot-seconds: all looked at, idle, and the idle ones' three parts.</summary>
        private static ref double total => ref Mine.total;
        private static ref double idle => ref Mine.idle;
        private static ref double purpose => ref Mine.purpose;
        private static ref double open => ref Mine.open;
        private static ref double nothing => ref Mine.nothing;
        private static Dictionary<string, double> purposes => Mine.purposes;
        private static Dictionary<string, double> reasons => Mine.reasons;
        private static Dictionary<string, double> tasks => Mine.tasks;
        /// <summary>The open tasks of this look (reused).</summary>
        private static List<FeedEntry> undone => Mine.undone;
        /// <summary>Since when each bot has been idle beside open work, and when it was named.</summary>
        private static Dictionary<Character, (double Since, double Said)> beside => Mine.beside;

        /// <summary>The module: its own look every two seconds, and the round reset.</summary>
        internal static Module Register() => new Module("閒置統計")
        {
            Tick = (manager, bot) => Look(),
            Reset = Reset,
        };

        /// <summary>RESULT: idle, idle beside open work and resting on purpose, in percent of the crew's time (-1: nothing seen).</summary>
        internal static int IdleShare => Percent(idle, total);
        /// <summary>RESULT: idle beside open work, percent of the crew's time.</summary>
        internal static int OpenShare => Percent(open, total);
        /// <summary>RESULT: idle on purpose, percent of the crew's time.</summary>
        internal static int PurposeShare => Percent(purpose, total);

        private static void Look()
        {
            double now = GameClock.Now;
            if (!Config.Enabled || !Config.IsAuthority || !Cadence.Due(ref nextLook, now, Every)) { return; }
            double dt = Math.Min(now - lastLook, 2 * Every);
            lastLook = now;
            if (dt <= 0.0 || !WorkBoard.Active) { return; }
            undone.Clear();
            foreach (var e in WorkFeed.Live())
            {
                if (!e.Offer.Advisory && now - e.FirstSeen >= Fresh && Leases.Holder(e.Offer.Key)?.Bot == null) { undone.Add(e); }
            }
            foreach (var bot in Roster.Bots) { Count(bot, now, dt); }
        }

        /// <summary>One bot's look: busy, or one of the three kinds of idle.</summary>
        private static void Count(Character bot, double now, double dt)
        {
            if (!WorldState.IsAble(bot) || (bot.AIController as HumanAIController)?.ObjectiveManager is not AIObjectiveManager manager) { return; }
            total += dt;
            if (manager.CurrentObjective is AIObjective current && !Roster.IdleLike(current))
            {
                beside.Remove(bot);
                return;
            }
            idle += dt;
            if (OnPurpose(bot) is string why)
            {
                purpose += dt;
                Add(purposes, why, dt);
                beside.Remove(bot);
                return;
            }
            FeedEntry nearest = null;
            string reason = null;
            var how = WorkBoard.Undone.Held;
            var lease = Leases.Of(bot);
            if (lease != null && WorkFeed.TryGet(lease.Key, out var own))
            {
                nearest = own;
                reason = "接了還沒動";
            }
            else foreach (var e in undone)
            {
                if (WorkBoard.WhyUndone(bot, e, out var h) is not string words || (reason != null && h >= how)) { continue; }
                nearest = e;
                reason = words;
                how = h;
            }
            if (nearest == null)
            {
                nothing += dt;
                beside.Remove(bot);
                return;
            }
            open += dt;
            Add(reasons, Short(reason), dt);
            Add(tasks, Short(nearest.Offer.Label), dt);
            if (!beside.TryGetValue(bot, out var b)) { beside[bot] = b = (now, double.NegativeInfinity); }
            if (now - b.Since < Long || now - b.Said < SaidFor) { return; }
            beside[bot] = (b.Since, now);
            Log.Detail(LogArea.Board, $"[CWP 閒置] {bot.Name} 閒了 {now - b.Since:0} 秒，「{nearest.Offer.Label}」沒人做：{reason}（還沒人接的共 {undone.Count} 件）", Color.LightGray);
        }

        /// <summary>A label or a reason by its kind: the words before the first "：" or "（".</summary>
        private static string Short(string words)
        {
            int cut = words.IndexOfAny(Cuts);
            return cut > 0 ? words.Substring(0, cut) : words;
        }

        private static readonly char[] Cuts = { '：', '（', '@' };

        private static void Add(Dictionary<string, double> into, string word, double dt)
        {
            if (into.Count >= MaxWords && !into.ContainsKey(word)) { word = "其他"; }
            into[word] = into.TryGetValue(word, out double was) ? was + dt : dt;
        }

        private static int Percent(double part, double of) => of <= 0.0 ? -1 : (int)Math.Round(100.0 * part / of);

        /// <summary>The largest of a tally as shares of the idle time ("打不開能放它的櫃子 12%、不在船上 9%").</summary>
        private static string Top(Dictionary<string, double> from, int most) => string.Join("、", from.OrderByDescending(p => p.Value).Take(most)
            .Where(p => Percent(p.Value, idle) > 0).Select(p => string.Format(CultureInfo.InvariantCulture, "{0} {1}%", p.Key, Percent(p.Value, idle))));

        /// <summary>
        /// The round line 閒置: the idle share of the crew's time, then its three parts as shares of the idle time, with the reasons
        /// and the tasks left lying. "" when nobody was looked at.
        /// </summary>
        internal static string RoundLine()
        {
            if (total <= 0.0) { return ""; }
            string line = $"閒置：閒 {IdleShare}%（{total / 60.0:0} 人分）";
            if (idle <= 0.0) { return line; }
            string Part(string name, double part, string words) => $"｜{name} {Percent(part, idle)}%{(words.Length > 0 ? $"（{words}）" : "")}";
            string left = open > 0.0 ? Top(reasons, 5) + "；放著的 " + Top(tasks, 5) : "";
            return line + "，其中" + Part("沒有事可做", nothing, "").Substring(1) + Part("有事沒人接", open, left) + Part("刻意待著", purpose, Top(purposes, 4));
        }

        /// <summary>Round start.</summary>
        private static void Reset()
        {
            nextLook = 0.0;
            lastLook = GameClock.Now;
            total = idle = purpose = open = nothing = 0.0;
            purposes.Clear();
            reasons.Clear();
            tasks.Clear();
            undone.Clear();
            beside.Clear();
        }
    }
}
