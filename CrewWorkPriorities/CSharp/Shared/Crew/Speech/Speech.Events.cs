// 2.22.2 (K1, SPEC-2.22.2-ADDENDUM §9.2): the speech limits. One event, one line, one speaker: the first bot to speak about
// an event (the caller's eventKey, else the topic and the text) owns it for <RuntimeFixes eventhold> seconds and anyone
// else's line about it is dropped. Caps: <RuntimeFixes botlines> lines a minute per bot and <RuntimeFixes shiplines> for the
// ship. Exempt from the caps: a stated Life stake, a sinking line (a stated Ship stake while the sub is sinking: 2.22.2
// review, spec-18), replies to a player (Ack, the 2.22.1 request replies). Switch <RuntimeFixes speechcaps> (false: the
// base's speech). An instruction to a player (SayTo, switch nobedcall, §20.3) is dropped as 不合時宜 when he is out of place.
// APPROX: without a stated stake, Alert/Help lines about Rescue, Medic, Buddy, FriendlyFire and FireLine count as Life, and
// Alert lines about SubAlert count as the sinking line.
// 2.22.2 (D7, the user's call): the per-minute caps apply only in a crisis (combat, boarded, sinking, an enemy vessel
// incident or a Life/Ship dead letter open): in calm the crew may talk as much as before. In a crisis small talk (Chatter)
// is not said at all. One event, one speaker holds in both.
using Barotrauma;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Speech with an event and a stake (2.22.2 §9.2), and the limits that read them.</summary>
    internal static partial class Speech
    {
        /// <summary>What the limits say about a line: pass (counted), exempt (said, not counted), or dropped and why.</summary>
        /// <remarks>
        /// 2.22.2 review (runtime-2): Calm, said in calm and not counted (calm lines filled the crisis windows). 2.25.2: Private, for
        /// one player's ears, neither counted nor capped (it took the crew's damage and boarder lines their places in a fight).
        /// </remarks>
        private enum Gate { Pass, Calm, Private, Exempt, Same, Bot, Ship, Chatter }

        /// <summary>
        /// 2.22.2 review (runtime-2): a warning that someone's life hangs on hearing it now (get out of the blast, the fire,
        /// the air or the pressure): a stated Life stake, so the crisis caps never drop it.
        /// </summary>
        internal static readonly Stake LifeWarning = new Stake(Layer.Life, 1f, 1f, 0f);

        /// <summary>The id prefix of 2.22.1's replies to a player's request (PlayerRequests.Reply).</summary>
        private const string ReplyPrefix = "cwp.request.";

        /// <summary>Pending identifies this reservation until the first delivery. A delivered event keeps its original hold.</summary>
        private static Dictionary<string, (Character Bot, double Until, Line Pending)> events => Mine.events;

        /// <summary>When each bot's counted lines of the last minute were said.</summary>
        private static Dictionary<Character, Queue<double>> botTimes => Mine.botTimes;

        /// <summary>When the ship's counted lines of the last minute were said.</summary>
        private static Queue<double> shipTimes => Mine.shipTimes;

        /// <summary>The round's counts: said (counted), exempt (by reason), dropped (same event, bot cap, ship cap, untimely).</summary>
        private static ref int capSaid => ref Mine.capSaid;
        private static ref int exemptLife => ref Mine.exemptLife;
        private static ref int exemptSink => ref Mine.exemptSink;
        private static ref int exemptReply => ref Mine.exemptReply;
        private static ref int droppedSame => ref Mine.droppedSame;
        private static ref int droppedBot => ref Mine.droppedBot;
        private static ref int droppedShip => ref Mine.droppedShip;
        private static ref int droppedUntimely => ref Mine.droppedUntimely;
        private static ref int droppedChatter => ref Mine.droppedChatter;

        /// <summary>
        /// <see cref="Say(Character, Talk, Topic, string, string, float, float, ChatMessageType?, bool, bool)"/> for one event
        /// (<paramref name="eventKey"/>: "fire:&lt;hull&gt;", "breach:&lt;gap&gt;"; null: the topic and text) with what is at stake
        /// (default: none stated). The speech limits read both.
        /// </summary>
        internal static bool Say(Character bot, Talk kind, Topic topic, string text, string id, string eventKey, Stake stake, float cooldown = 30f,
            float delay = 0f, ChatMessageType? type = ChatMessageType.Radio, bool crew = false, bool fresh = false)
        {
            try { return SayLine(bot, kind, topic, text, id, cooldown, delay, type, crew, fresh, eventKey, stake); }
            catch (Exception e) { ModLog.Error("Speech.Say", e); return false; }
        }

        /// <summary>
        /// The limits' verdict on a line about to be said (nothing recorded yet): dropped when another bot owns its event, or
        /// (not exempt) when the bot or the ship is at its cap for the last minute. <paramref name="evKey"/>: the event the line
        /// is about (null: none; an exempt line without the caller's key has none, so two people's calls for help both go out).
        /// <paramref name="alone"/>: for one player's ears (<see cref="Tell"/>), so the caps don't ask.
        /// </summary>
        private static Gate Admit(Character bot, Talk kind, Topic topic, string text, string id, string eventKey, Stake stake, bool alone, double now, out string evKey, out int exempt)
        {
            evKey = null;
            exempt = 0;
            if (!Policy.Caps) { return Gate.Pass; }
            exempt = ExemptReason(kind, topic, stake, id);
            evKey = eventKey ?? (exempt != 0 ? null : $"{(int)topic}|{text}");
            if (evKey != null && events.TryGetValue(evKey, out var owner) && owner.Bot != bot && now < owner.Until && !owner.Bot.Removed)
            {
                droppedSame++;
                return Gate.Same;
            }
            if (exempt != 0) { return Gate.Exempt; }
            if (alone) { return Gate.Private; }
            if (!Policy.InCrisis) { return Gate.Calm; }
            if (kind == Talk.Chatter) { droppedChatter++; return Gate.Chatter; }
            if (botTimes.TryGetValue(bot, out var mine) && Trim(mine, now) >= Policy.BotCap) { droppedBot++; return Gate.Bot; }
            if (Trim(shipTimes, now) >= Policy.ShipCap) { droppedShip++; return Gate.Ship; }
            return Gate.Pass;
        }

        /// <summary>A line the limits let through is said or queued: its event is the bot's now; a counted line counts, an exempt one by its reason.</summary>
        private static void Admitted(Gate gate, int exempt, Line line, string evKey, double now)
        {
            if (!Policy.Caps) { return; }
            var bot = line.Bot;
            if (evKey != null)
            {
                if (!events.TryGetValue(evKey, out var owner) || owner.Bot != bot || now >= owner.Until)
                {
                    if (events.Count > PruneAt) { PruneEvents(now); }
                    line.EventKey = evKey;
                    events[evKey] = owner = (bot, now + Policy.EventHold, line);
                }
                // A speaker may queue two lines about the same event. Either delivery commits the hold.
                if (owner.Pending != null)
                {
                    line.Reservation = owner.Pending;
                    owner.Pending.Waiting++;
                }
            }
            if (gate == Gate.Exempt)
            {
                if (exempt == 1) { exemptLife++; }
                else if (exempt == 2) { exemptSink++; }
                else { exemptReply++; }
                return;
            }
            capSaid++;
            // D7: the caps count only what is said in a crisis (a calm minute's talk no longer drops the first crisis lines).
            if (gate == Gate.Calm || gate == Gate.Private) { return; }
            if (!botTimes.TryGetValue(bot, out var mine)) { botTimes[bot] = mine = new Queue<double>(); }
            mine.Enqueue(now);
            shipTimes.Enqueue(now);
        }

        /// <summary>An old cancellation cannot free a newer reservation, even by the same speaker.</summary>
        private static void FinishEvent(Line line, bool sent)
        {
            var token = line.Reservation;
            line.Reservation = null;
            if (token == null || !events.TryGetValue(token.EventKey, out var owner) || owner.Pending != token) { return; }
            if (sent) { events[token.EventKey] = (owner.Bot, owner.Until, null); }
            else if (--token.Waiting == 0) { events.Remove(token.EventKey); }
        }

        /// <summary>Withdraw only the unsent line's own holds. Also used by queue removal predicates.</summary>
        private static bool Discard(Line line)
        {
            FinishEvent(line, sent: false);
            if (line.Key.IsEmpty || line.CooldownUntil <= 0) { return true; }
            var key = (line.Bot, line.Key);
            if (botUntil.TryGetValue(key, out double until) && until == line.CooldownUntil) { botUntil.Remove(key); }
            if (line.Crew && crewUntil.TryGetValue(line.Key, out until) && until == line.CooldownUntil) { crewUntil.Remove(line.Key); }
            line.CooldownUntil = 0;
            return true;
        }

        /// <summary>
        /// Why a line is exempt from the caps: 1 life (a stated Life stake; without one, APPROX: an Alert or Help line about
        /// rescue, a medic, a buddy, friendly fire or a firing line), 2 sinking (a stated Ship stake; without one, APPROX: a
        /// sub alert), 3 a reply to a player's request; 0 not exempt. default(Stake) is "not stated" (Explicit false).
        /// </summary>
        private static int ExemptReason(Talk kind, Topic topic, Stake stake, string id)
        {
            if (stake.Explicit && stake.Layer == Layer.Life) { return 1; }
            // 2.22.2 review (spec-18): a Ship stake is the sinking line only while the sub sinks (a repair or a pump's line is capped).
            if (stake.Explicit && stake.Layer == Layer.Ship) { return (Sinking?.Invoke() ?? false) ? 2 : 0; }
            if (id != null && id.StartsWith(ReplyPrefix, StringComparison.Ordinal)) { return 3; }
            if (stake.Explicit) { return 0; }
            bool urgent = kind == Talk.Alert || kind == Talk.Help;
            if (urgent && (topic == Topic.Rescue || topic == Topic.Medic || topic == Topic.Buddy || topic == Topic.FriendlyFire || topic == Topic.FireLine))
            {
                return 1;
            }
            if (kind == Talk.Alert && topic == Topic.SubAlert) { return 2; }
            return 0;
        }

        /// <summary>
        /// 2.22.4 (§3.1): the ship mode's crisis (Combat, Flooding or Abandon, or a Life/Ship dead letter) once the mode is live,
        /// else the 2.22.3 flags (ShipSignalSource.FlagCrisis or <see cref="Unsettled"/>; App/Wiring.cs, 2.22.10 review
        /// cleanup-3: a faulted mode never reads as calm). Null (nothing wired): <see cref="Policy.InCrisis"/> reads
        /// <see cref="Unsettled"/> instead.
        /// </summary>
        internal static Func<bool?> ShipCrisis;

        /// <summary>
        /// The upper layers' part of the 2.22.3 crisis (App/Wiring.cs): the sub sinking, or the board not calm. Still read: by
        /// <see cref="ShipCrisis"/> while the ship mode is not live, by <see cref="Policy.InCrisis"/> when ShipCrisis is not
        /// wired, and by ShipSignalSource (the old-flags comparison, the gates' Calm fallback). Never remove it.
        /// </summary>
        internal static Func<bool> Unsettled;

        /// <summary>2.22.2 review (spec-18): the sub is sinking now (App/Wiring.cs); a Ship stake is a sinking line only then.</summary>
        internal static Func<bool> Sinking;

        /// <summary>
        /// 2.22.2 review (spec-9, §20.3): is the player out of place for an instruction now (App/Wiring.cs: Surgery's rule)?
        /// The bool: the line is meant for him away from home (only a hostile in his room or a recent hit counts then).
        /// </summary>
        internal static Func<Character, double, bool, bool> OutOfPlace;

        /// <summary>
        /// 2.22.2 (§20.3, switch nobedcall): an instruction to <paramref name="to"/> (topic Medic, or Talk.Help). A player who
        /// is out of place (not at home or in our station, a hostile in his room, hurt by an attacker in the last 15 s) is not
        /// told: the line is dropped and counted as 不合時宜. <paramref name="awayOk"/>: a line meant for him away from home.
        /// </summary>
        internal static bool SayTo(Character bot, Character to, Talk kind, Topic topic, string text, string id, float cooldown = 30f,
            bool crew = false, bool awayOk = false)
        {
            try
            {
                if (to != null && to.IsPlayer && (topic == Topic.Medic || kind == Talk.Help)
                    && (OutOfPlace?.Invoke(to, GameClock.Now, awayOk) ?? false))
                {
                    CountUntimely();
                    return false;
                }
            }
            catch (Exception e) { ModLog.Error("Speech.SayTo", e); }
            return Say(bot, kind, topic, text, id, cooldown, crew: crew);
        }

        /// <summary>
        /// 2.22.4 K2 (§9, bot.ordered.needed): <see cref="SayTo(Character, Character, Talk, Topic, string, string, float, bool, bool)"/>
        /// for one event with what is at stake (the limits read both): the same out-of-place gate for the player, then
        /// <see cref="Say(Character, Talk, Topic, string, string, string, Stake, float, float, ChatMessageType?, bool, bool)"/>.
        /// </summary>
        internal static bool SayTo(Character bot, Character to, Talk kind, Topic topic, string text, string id, string eventKey, Stake stake,
            float cooldown = 30f)
        {
            try
            {
                if (to != null && to.IsPlayer && (topic == Topic.Medic || kind == Talk.Help)
                    && (OutOfPlace?.Invoke(to, GameClock.Now, false) ?? false))
                {
                    CountUntimely();
                    return false;
                }
            }
            catch (Exception e) { ModLog.Error("Speech.SayTo", e); }
            return Say(bot, kind, topic, text, id, eventKey, stake, cooldown);
        }

        /// <summary>An order acknowledgement (<see cref="Ack"/>) went out: a reply to a player, exempt.</summary>
        private static void CountReply()
        {
            if (Policy.Caps) { exemptReply++; }
        }

        /// <summary>
        /// 2.22.2 (§20.3, switch nobedcall): an instruction to a player that was not said because it was out of place (he is
        /// not at home or in our station, a hostile is in his room, or an attacker hurt him in the last 15 s).
        /// </summary>
        internal static void CountUntimely() => droppedUntimely++;

        /// <summary>Drops the times older than a minute; the count left.</summary>
        private static int Trim(Queue<double> times, double now)
        {
            while (times.Count > 0 && (now - times.Peek() >= Policy.CapWindow || times.Peek() > now)) { times.Dequeue(); }
            return times.Count;
        }

        /// <summary>Forgets events whose hold is over (or whose owner is gone).</summary>
        private static void PruneEvents(double now)
        {
            var old = new List<string>();
            foreach (var pair in events)
            {
                if (now >= pair.Value.Until || pair.Value.Bot.Removed) { old.Add(pair.Key); }
            }
            foreach (var key in old) { events.Remove(key); }
        }

        /// <summary>
        /// The round line "[CWP 回合] 台詞：說出 N｜省略 M（同一件事 a、每人上限 b、全船上限 c、不合時宜 d）｜豁免 e（人命 x、下沉 y、回答玩家 z）"
        /// (N counts every line said, exempt ones included); null with speechcaps off (the base counted none of it).
        /// </summary>
        internal static string CapsRoundLine()
        {
            if (!Policy.Caps) { return null; }
            int exempt = exemptLife + exemptSink + exemptReply;
            int dropped = droppedSame + droppedBot + droppedShip + droppedUntimely + droppedChatter;
            return $"[CWP 回合] 台詞：說出 {capSaid + exempt}｜省略 {dropped}（同一件事 {droppedSame}、戰時閒聊 {droppedChatter}、每人上限 {droppedBot}、全船上限 {droppedShip}、不合時宜 {droppedUntimely}）" +
                $"｜豁免 {exempt}（人命 {exemptLife}、下沉 {exemptSink}、回答玩家 {exemptReply}）";
        }

        /// <summary>For the live check: the counted lines of the last minute of a bot and of the ship (the caps' current load).</summary>
        internal static (int Bot, int Ship) CapLoad(Character bot, double now) =>
            (bot != null && botTimes.TryGetValue(bot, out var mine) ? Trim(mine, now) : 0, Trim(shipTimes, now));

        /// <summary>For the live check: the round's said / exempt / dropped counts.</summary>
        internal static (int Said, int Exempt, int Dropped) CapCounts() =>
            (capSaid, exemptLife + exemptSink + exemptReply, droppedSame + droppedBot + droppedShip + droppedUntimely + droppedChatter);

        /// <summary>cwp_status's speech line: what was said by kind and topic, and what was skipped and why (moved here in 2.22.2).</summary>
        public static string Summary()
        {
            if (!Enabled || Level == SpeechLevel.Off) { return "對話：關閉"; }
            int total = said.Sum();
            string kinds = string.Join("、", Enumerable.Range(0, said.Length).Where(i => said[i] > 0).Select(i => $"{TalkNames[i]} {said[i]}"));
            var top = Enumerable.Range(0, topicSaid.Length).Where(i => topicSaid[i] > 0).OrderByDescending(i => topicSaid[i]).Take(6)
                .Select(i => $"{TopicNames[i]} {topicSaid[i]}");
            var skipped = new List<string>();
            if (mutedRepeat > 0) { skipped.Add($"冷卻中 {mutedRepeat}"); }
            if (mutedBusy > 0) { skipped.Add($"太密 {mutedBusy}"); }
            if (mutedStale > 0) { skipped.Add($"輪到時已不能說話 {mutedStale}"); }
            if (mutedLevel > 0) { skipped.Add($"等級 {mutedLevel}"); }
            if (mutedTopic > 0) { skipped.Add($"靜音 {mutedTopic}"); }
            if (mutedVanilla > 0) { skipped.Add($"原版重複台詞 {mutedVanilla}"); }
            if (mutedQuiet > 0) { skipped.Add($"原版雜訊台詞 {mutedQuiet}"); }
            string waiting = queue.Count > 0 ? $"｜排隊中 {queue.Count}" : "";
            string muted = Muted.Count > 0 ? $"｜靜音主題：{string.Join("、", Muted.Select(t => TopicNames[(int)t]))}" : "";
            return $"對話（{LevelNames[(int)Level]}）：說了 {total} 句" +
                (total > 0 ? $"（{kinds}｜{string.Join("、", top)}）" : "") +
                (skipped.Count > 0 ? $"｜略過 {string.Join("、", skipped)}" : "") + waiting + muted;
        }
    }
}
