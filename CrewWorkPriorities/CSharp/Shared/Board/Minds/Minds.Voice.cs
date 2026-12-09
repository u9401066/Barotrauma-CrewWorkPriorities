// 2.21.0 minds (WP7): the lines in character (Texts/Lines/Minds.*: mind.<act>[.<reason>].<group>.<n>) and the journal.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>How a mind says what it does: one line in its trait's voice, and always one journal line (規則 or 性格).</summary>
    internal static partial class Minds
    {
        /// <summary>The same act on the same task is said once per this many seconds, per act.</summary>
        private static double HoldFor(MindAct act) => act switch
        {
            MindAct.Decline => MindRules.DeclineHold,
            MindAct.ProposeRelief => 120.0,
            MindAct.Drafted or MindAct.AskHelp => 30.0,
            _ => 60.0,
        };

        private static readonly Dictionary<(int, MindAct, WorkKey), double> voiced = new Dictionary<(int, MindAct, WorkKey), double>();
        /// <summary>When each bot last said a decline on the radio, whatever the task (one a minute: several keys don't make several lines).</summary>
        private static readonly Dictionary<int, double> declineSaid = new Dictionary<int, double>();
        /// <summary>A bot says at most one decline line in this many seconds.</summary>
        private const double DeclineLineGap = 60.0;

        /// <summary>
        /// The Traditional Chinese fallback of each line (the neutral group's first variant), said when the Texts file has
        /// no line in the speech language.
        /// </summary>
        private static string Fallback(string id) => id switch
        {
            "mind.decline.danger" => "那裡有敵人，我不去，[who] 可以去。",
            "mind.decline.exhausted" => "我累壞了，讓 [who] 去吧。",
            "mind.decline.shaken" => "我還在發抖……讓 [who] 去好嗎？",
            "mind.decline.distrust" => "那邊有人拿著槍亂來，我不過去。",
            "mind.decline.nottrade" => "這不是我的本行，[who] 比我在行。",
            // 2.21.1 (2b', <MindFixes noguess>): the same refusals without a guessed name.
            "mind.decline.danger.alone" => "那裡有敵人，我不去。",
            "mind.decline.exhausted.alone" => "我累壞了，這次不去。",
            "mind.decline.shaken.alone" => "我還在發抖……這次不去。",
            "mind.decline.nottrade.alone" => "這不是我的本行。",
            "mind.reluctant" => "……好吧，我去。",
            "mind.drafted" => "沒人去的話，我去。",
            "mind.volunteer" => "沒人去？我去。",
            "mind.askcover" => "[room] 有敵人，誰來掩護我？",
            "mind.askcover.none" => "沒人能陪我……我自己去。",
            "mind.askhelp" => "我走不開，誰能幫個忙？",
            "mind.proposerelief" => "我做夠久了，誰來接手？",
            "mind.ack.yes" => "收到。",
            "mind.ack.feared" => "一定要我去嗎……是。",
            "mind.word.someone" => "別人",
            _ => "",
        };

        /// <summary>Every act line id of the catalog (each in every group, two variants, three languages).</summary>
        internal static readonly string[] LineIds =
        {
            "mind.decline.danger", "mind.decline.exhausted", "mind.decline.shaken", "mind.decline.distrust", "mind.decline.nottrade",
            "mind.reluctant", "mind.drafted", "mind.volunteer", "mind.askcover", "mind.askcover.none", "mind.askhelp",
            "mind.proposerelief", "mind.ack.yes", "mind.ack.feared",
            "mind.decline.danger.alone", "mind.decline.exhausted.alone", "mind.decline.shaken.alone", "mind.decline.nottrade.alone",
        };

        /// <summary>
        /// 2.21.1 (2b', &lt;MindFixes noguess&gt;): a refusal whose line names who could go instead is said without the name
        /// (the ".alone" line): the one named was a guess, often not the one who took it. Said at once all the same.
        /// </summary>
        private static string Unguessed(string id) =>
            Fixes.NoGuess.On && id is "mind.decline.danger" or "mind.decline.exhausted" or "mind.decline.shaken" or "mind.decline.nottrade" ? id + ".alone" : id;

        /// <summary>The act in the journal's words.</summary>
        private static string ActWord(MindAct act) => act switch
        {
            MindAct.Decline => "拒絕",
            MindAct.Reluctant => "勉強接下",
            MindAct.Volunteer => "自願",
            MindAct.AskCover => "要求掩護",
            MindAct.AskHelp => "求援",
            MindAct.ProposeRelief => "請人接班",
            MindAct.Drafted => "被指派",
            MindAct.AckOrder => "回覆命令",
            _ => "接下",
        };

        /// <summary>The line's id for an act without one of its own.</summary>
        private static string DefaultLine(MindAct act) => act switch
        {
            MindAct.Reluctant => "mind.reluctant",
            MindAct.Volunteer => "mind.volunteer",
            MindAct.AskCover => "mind.askcover",
            MindAct.AskHelp => "mind.askhelp",
            MindAct.ProposeRelief => "mind.proposerelief",
            MindAct.Drafted => "mind.drafted",
            MindAct.AckOrder => "mind.ack.yes",
            _ => "",
        };

        /// <summary>Says the verdict (once per hold) in the bot's voice and journals it; AskCover also asks the crew for a cover.</summary>
        private static void VoiceNow(Character bot, MindVerdict verdict, WorkOffer offer)
        {
            if (bot == null || verdict.Act == MindAct.Accept || !Config.IsAuthority) { return; }
            var mind = Of(bot);
            if (mind == null) { return; }
            double now = Timing.TotalTime;
            var once = (bot.ID, verdict.Act, offer.Key);
            if (voiced.TryGetValue(once, out double until) && now < until) { return; }
            if (voiced.Count > 256) { Prune(now); }
            voiced[once] = now + HoldFor(verdict.Act);
            CountAct(verdict, offer, now);
            string id = verdict.Line.Length > 0 && verdict.Act != MindAct.Drafted ? verdict.Line : DefaultLine(verdict.Act);
            if (verdict.Act == MindAct.Decline) { id = Unguessed(id); }
            string tail = "";
            if (verdict.Act == MindAct.AskCover)
            {
                // The words follow what the request did, not what the caller guessed.
                bool asked = AskCover(bot, offer, now);
                tail = asked ? " → 已請求掩護" : " → 沒人能陪，自己去";
                if (!asked) { id = "mind.askcover.none"; }
                else if (id == "mind.askcover.none") { id = "mind.askcover"; }
            }
            var site = HullById(offer.SiteHull) ?? bot.CurrentHull;
            string who = id.EndsWith(".alone", StringComparison.Ordinal) ? "" : Alternative(bot, offer.Key);
            string text = LineFor(mind, id, offer.Key.GetHashCode(), ("name", bot.Name), ("who", who), ("room", Awareness.RoomName(site)));
            bool rule = verdict.Act == MindAct.Drafted || verdict.Reason == DeclineReason.Rule || verdict.Reason == DeclineReason.Unfit;
            bool quiet = verdict.Act == MindAct.Decline && declineSaid.TryGetValue(bot.ID, out double said) && now - said < DeclineLineGap;
            if (Settings.Lines && !LegacyRound && text.Length > 0 && !quiet)
            {
                if (verdict.Act == MindAct.Decline) { declineSaid[bot.ID] = now; }
                var kind = verdict.Act is MindAct.Drafted or MindAct.AskHelp ? Talk.Help : Talk.Report;
                Speech.Say(bot, kind, Topic.Mind, text, $"cwpmind.{(int)verdict.Act}.{bot.ID}.{offer.Key}", 0f, fresh: kind == Talk.Report);
            }
            Journal.Note(Journal.Mind, $"{bot.Name}（{TraitSource.NameOf(bot)}）：{ActWord(verdict.Act)} {offer.Label}（{(rule ? "規則" : "性格")}：{Why(bot, verdict, offer)}）{tail}");
            if (verdict.Act == MindAct.Decline) { journalled.Add((bot.ID, offer.Key)); }
        }

        /// <summary>Why, in the journal's words ("那裡有敵人，Brady 可以去", "沒人肯去").</summary>
        private static string Why(Character bot, in MindVerdict verdict, in WorkOffer offer)
        {
            switch (verdict.Act)
            {
                case MindAct.Decline:
                    // 2.21.1 (2b'): no guessed name in the journal either; how many others could is what the decline needed.
                    return Fixes.NoGuess.On ? $"{MindRules.Words(verdict.Reason)}，留給別人" : $"{MindRules.Words(verdict.Reason)}，{Alternative(bot, offer.Key)} 可以去";
                case MindAct.Reluctant:
                    // The floor that actually made it undeclinable (Leases.Floor's order of reasons; "沒有別人" only when none
                    // of the offer's own reasons holds, which leaves the missing alternative).
                    string floor = offer.Critical ? "人命或船等不了" : (offer.Needs & WorkNeeds.ForPlayer) != 0 ? "是玩家的事"
                        : offer.Floor ? "損管工作，不能推" : offer.Class == WorkClass.Chore ? "雜事不能推" : "沒有別人";
                    return $"{MindRules.Words(verdict.Reason)}，但{floor}";
                case MindAct.Drafted:
                    return "沒人肯去";
                case MindAct.Volunteer:
                    // Said at the grant, so the open time is the one Consider saw (the holder is this bot by now).
                    return "沒人接，已經超過 30 秒";
                case MindAct.AskCover:
                    return "那裡有敵人";
                case MindAct.AskHelp:
                    return "走不開";
                case MindAct.ProposeRelief:
                    return "做太久了";
                default:
                    return MindRules.Words(verdict.Reason);
            }
        }

        /// <summary>
        /// The line <paramref name="id"/> in the mind's group and a seeded variant, in the speech language (the zh-TW fallback
        /// when missing), placeholders filled, cut to chat length.
        /// </summary>
        private static string LineFor(Mind mind, string id, int occasion, params (string Key, string Value)[] vars)
        {
            if (string.IsNullOrEmpty(id)) { return ""; }
            // Another package's own line (e.g. the warden's "fuel.…"): said as it is, without the trait's group.
            if (!id.StartsWith("mind.", StringComparison.Ordinal)) { return MindRules.Cut(Lines.Get(id, "", vars)); }
            int n = MindRules.Variant(mind.State.Seed, occasion ^ mind.Occasion++);
            return MindRules.Cut(Lines.Get($"{id}.{GroupOf(mind)}.{n}", Fallback(id), vars));
        }

        /// <summary>Another bot who could go (able, managed, hasn't declined it), for "[who] 可以去"; "別人" when none is known.</summary>
        private static string Alternative(Character bot, WorkKey key)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c != bot && Config.IsManagedBot(c) && WorldState.IsAble(c) && !Declined(c, key) && c.Submarine == bot.Submarine) { return c.Name; }
            }
            return Lines.Get("mind.word.someone", Fallback("mind.word.someone"));
        }
    }
}
