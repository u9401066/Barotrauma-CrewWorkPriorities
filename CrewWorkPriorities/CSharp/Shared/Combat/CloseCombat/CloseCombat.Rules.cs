using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 近身協同's reason table (2.21.3, IA7): every rule that holds, moves, asks or switches a weapon has one word, one
    /// Traditional Chinese text and one audit counter, and every line and count names it. The console line is
    /// "[CWP 協同] 名字 text：detail（規則：word）" at most every 10 s per bot and rule; every transition is counted.
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>The mechanism every coordination line and count names.</summary>
        internal const string Coord = Audit.Mechanism.CloseCoord;

        /// <summary>The coordination rules (A-S, A-N, A-H).</summary>
        internal enum Rule
        {
            /// <summary>A non-fighter's melee on an armed boarder refused while someone shoots it (NO_MELEE).</summary>
            NoMelee,
            /// <summary>A crewmate steps out of the line (STAND_ASIDE).</summary>
            StandAside,
            /// <summary>A stood-aside crewmate fights back (SELF_DEFENCE).</summary>
            SelfDefence,
            /// <summary>A shooter calls a losing bot back.</summary>
            CallBot,
            /// <summary>A shooter calls a losing player back.</summary>
            CallPlayer,
            /// <summary>A held shooter switches to melee from the far side (MELEE_ASSIST).</summary>
            Assist,
            /// <summary>A held shooter keeps its distance (STANDOFF).</summary>
            Standoff,
            /// <summary>A held shooter too close backs off (BACK_OFF).</summary>
            BackOff,
            /// <summary>A shooter goes round to another door (FLANK).</summary>
            Flank,
            /// <summary>A flank given up.</summary>
            FlankAbandon,
            /// <summary>No flank post.</summary>
            FlankNone,
            /// <summary>A capped shooter takes another intruder first (RETARGET).</summary>
            Retarget,
            /// <summary>Vanilla's own ray held the shot (A-H, path b).</summary>
            VanillaHold,
            /// <summary>A shot held because a crewmate is wrapped up with the target (HOLD_TANGLED).</summary>
            TangleHold,
        }

        /// <summary>Each rule's word (its audit counter and trace key) and what it means.</summary>
        internal static readonly (Rule Rule, string Word, string Text)[] Rules =
        {
            (Rule.NoMelee, "不近身", "不跟有武器的敵人近身（有人在開槍）"),
            (Rule.StandAside, "退開", "退開讓出射線"),
            (Rule.SelfDefence, "自衛", "退開中被纏住，自己打"),
            (Rule.CallBot, "叫退：bot", "叫纏鬥中居下風的隊友退開"),
            (Rule.CallPlayer, "叫退：玩家", "叫纏鬥中居下風的玩家退後"),
            (Rule.Assist, "換近戰", "被纏鬥擋住，從另一側換近戰幫忙"),
            (Rule.Standoff, "守距", "被纏鬥擋住，停在射程外不往前擠"),
            (Rule.BackOff, "後退", "離纏鬥太近，往後退"),
            (Rule.Flank, "側翼", "改從另一個門打"),
            (Rule.FlankAbandon, "側翼放棄", "放棄繞路"),
            (Rule.FlankNone, "側翼：沒有位置", "想繞路但沒有合適的位置"),
            (Rule.Retarget, "轉目標", "射手已滿或被纏鬥擋住，先打另一個沒人打的入侵者"),
            (Rule.VanillaHold, "原版擋槍", "原版射線測試擋下這一槍（隊友在射線上）"),
            (Rule.TangleHold, "纏鬥停火", "隊友跟目標纏在一起，停火"),
        };

        /// <summary>The last coordination log per (bot, rule) (10 s apart).</summary>
        private static readonly Dictionary<(Character, Rule), double> coordLog = new Dictionary<(Character, Rule), double>();
        /// <summary>The last rule that acted for each bot (M-A3's "最後動作").</summary>
        private static readonly Dictionary<Character, (Rule Rule, double At)> lastRule = new Dictionary<Character, (Rule, double)>();

        /// <summary>A rule's word ("換近戰").</summary>
        internal static string WordOf(Rule rule) => Rules.First(r => r.Rule == rule).Word;

        /// <summary>A rule's text.</summary>
        internal static string TextOf(Rule rule) => Rules.First(r => r.Rule == rule).Text;

        /// <summary>
        /// A rule's audit counter: its word, with the reason where the spec keys it ("自衛：被打", "側翼放棄：逾時",
        /// "側翼：沒有位置（太遠）", "轉目標：纏鬥中改打別隻").
        /// </summary>
        internal static string CounterOf(Rule rule, string why) => string.IsNullOrEmpty(why) ? WordOf(rule) : rule switch
        {
            Rule.SelfDefence or Rule.FlankAbandon => $"{WordOf(rule)}：{why}",
            Rule.FlankNone => $"{WordOf(rule)}（{why}）",
            Rule.Retarget => $"{WordOf(rule)}：{why}",
            _ => WordOf(rule),
        };

        /// <summary>
        /// One transition of a coordination rule: counted (audit and the scenario's trace) and logged ("[CWP 協同]", 10 s per
        /// bot and rule). <paramref name="why"/>: the reason that keys the counter; <paramref name="detail"/>: the rest of the line.
        /// </summary>
        private static void Coordinate(Rule rule, Character bot, string detail, string why = null, double? at = null)
        {
            double now = at ?? Timing.TotalTime;
            Audit.Count(Coord, CounterOf(rule, why));
            Count(WordOf(rule));
            if (bot == null) { return; }
            if (lastRule.Count > 64) { lastRule.Clear(); }
            lastRule[bot] = (rule, now);
            if (coordLog.TryGetValue((bot, rule), out double last) && now - last < LogRepeat) { return; }
            if (coordLog.Count > 256) { coordLog.Clear(); }
            coordLog[(bot, rule)] = now;
            string reason = string.IsNullOrEmpty(why) ? "" : $"（{why}）";
            DebugConsole.NewMessage($"[CWP 協同] {bot.Name} {TextOf(rule)}{reason}{(string.IsNullOrEmpty(detail) ? "" : "：" + detail)}（規則：{WordOf(rule)}）", Color.Khaki);
        }

        /// <summary>The last coordination rule that acted for <paramref name="bot"/> and when (null: none this round).</summary>
        internal static (Rule Rule, double At)? LastRuleOf(Character bot) => bot != null && lastRule.TryGetValue(bot, out var r) ? r : null;

        /// <summary>A line through Speech with its text from Texts/Lines (zh-TW fallback), close by, with its own cooldown.</summary>
        private static void SayLine(Character bot, Talk kind, string id, string zhTw, float cooldown, params (string Key, string Value)[] vars)
        {
            if (bot == null || !bot.CanSpeak) { return; }
            Speech.Say(bot, kind, Topic.FriendlyFire, Lines.Get(id, zhTw, vars), "cwp" + id, cooldown, type: null);
        }
    }
}
