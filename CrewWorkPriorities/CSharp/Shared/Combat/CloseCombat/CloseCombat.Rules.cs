using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 近身協同's reason table (2.21.3, IA7): every rule that holds, moves or asks has one word, one Traditional Chinese text
    /// and one audit counter, and every line and count names it. The console line is "[CWP 協同] 名字 text：detail（規則：word）"
    /// at most every 10 s per bot and rule; every transition is counted. 2.22.2 M1: only the stand-aside rules are left
    /// (NO_MELEE, STAND_ASIDE, SELF_DEFENCE); the shooters' moves and their rows are gone.
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>The mechanism every coordination line and count names.</summary>
        internal const string Coord = Audit.Mechanism.CloseCoord;

        /// <summary>The coordination rules left in 2.22.2 (A-N: stand aside).</summary>
        internal enum Rule
        {
            /// <summary>A non-fighter's melee on an armed boarder refused while someone shoots it (NO_MELEE).</summary>
            NoMelee,
            /// <summary>A crewmate steps out of the line (STAND_ASIDE).</summary>
            StandAside,
            /// <summary>A stood-aside crewmate fights back (SELF_DEFENCE).</summary>
            SelfDefence,
        }

        /// <summary>Each rule's word (its audit counter and trace key) and what it means.</summary>
        internal static readonly (Rule Rule, string Word, string Text)[] Rules =
        {
            (Rule.NoMelee, "不近身", "不跟有武器的敵人近身（有人在開槍）"),
            (Rule.StandAside, "退開", "退開讓出射線"),
            (Rule.SelfDefence, "自衛", "退開中被纏住，自己打"),
        };

        /// <summary>The last coordination log per (bot, rule) (10 s apart).</summary>
        private static readonly Dictionary<(Character, Rule), double> coordLog = new Dictionary<(Character, Rule), double>();

        /// <summary>A rule's word ("換近戰").</summary>
        internal static string WordOf(Rule rule) => Rules.First(r => r.Rule == rule).Word;

        /// <summary>A rule's text.</summary>
        internal static string TextOf(Rule rule) => Rules.First(r => r.Rule == rule).Text;

        /// <summary>A rule's audit counter: its word, with the reason where the spec keys it ("自衛：被打").</summary>
        internal static string CounterOf(Rule rule, string why) => string.IsNullOrEmpty(why) ? WordOf(rule) : rule switch
        {
            Rule.SelfDefence => $"{WordOf(rule)}：{why}",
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
            if (coordLog.TryGetValue((bot, rule), out double last) && now - last < LogRepeat) { return; }
            if (coordLog.Count > 256) { coordLog.Clear(); }
            coordLog[(bot, rule)] = now;
            string reason = string.IsNullOrEmpty(why) ? "" : $"（{why}）";
            Log.Line($"[CWP 協同] {bot.Name} {TextOf(rule)}{reason}{(string.IsNullOrEmpty(detail) ? "" : "：" + detail)}（規則：{WordOf(rule)}）", Color.Khaki);
        }

        /// <summary>A line through Speech with its text from Texts/Lines (zh-TW fallback), close by, with its own cooldown.</summary>
        private static void SayLine(Character bot, Talk kind, string id, string zhTw, float cooldown, params (string Key, string Value)[] vars)
        {
            if (bot == null || !bot.CanSpeak) { return; }
            Speech.Say(bot, kind, Topic.FriendlyFire, Lines.Get(id, zhTw, vars), "cwp" + id, cooldown, type: null);
        }
    }
}
