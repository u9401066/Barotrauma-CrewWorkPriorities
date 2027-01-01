using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The one way CWP bots talk. Every line has a kind (<see cref="Talk"/>) and a topic (<see cref="Topic"/>):
    /// the level and the mute list decide whether it's said, its cooldown keeps it from repeating (per bot, or crew-wide
    /// for lines about one shared thing), and reports and chatter wait their turn in our own queue so the radio isn't
    /// flooded: a gap per bot and crew-wide, a longer one for chatter. A report waits up to <see cref="Policy.MaxWait"/>
    /// (one-off status lines aren't lost in a burst), one that only means something right now ("fresh": "I'm going to
    /// the turret") and chatter up to <see cref="Policy.FreshWait"/>; longer than that it isn't said. Alerts and calls for help
    /// go out at once and drop the same bot's queued fresh lines on that topic (they'd come out stale, after the alert).
    /// A queued line is only said if the bot can still talk then, and small talk only if no crisis began meanwhile (2.26.0).
    /// Lines go out through <see cref="Character.Speak"/>
    /// with their id, so vanilla's own lines with that id still wait.
    /// </summary>
    internal static partial class Speech
    {
        internal static Module Register() => new Module("對話")
        {
            Tick = (m, c) => Flush(),
            Reset = Lines.Forget,
            Sections = new[] { new SettingsSection("Speech", Load) },
            // Vanilla lines every bot says about the same thing go out once for the crew (after the other prefixes,
            // so the hold only starts for a line nothing else held back).
            Patches = p => p.Patch(typeof(Character), nameof(Character.Speak), typeof(Speech), prefix: nameof(VanillaSpeakPrefix), priority: Patcher.Last)
        };

        private static readonly string[] TalkNames = { "警告", "求援", "回報", "閒聊" };
        private static readonly string[] TopicNames =
        {
            "敵蹤", "砲位", "送彈", "彈藥庫存", "射線", "友傷", "配槍", "畫皮", "抗生素", "陪同", "船況",
            "自救", "互助", "救援", "救護", "損管", "泡沫", "潛水裝", "換裝", "收納", "自我照護", "回船", "工作",
            "乘客", "協作", "整備", "掌舵", "水密門", "擊殺", "線索",
            "人手", "性格",
        };
        private static readonly string[] LevelNames = { "關閉", "安靜（只有警告、求援）", "一般（警告、求援、回報）", "多話（含閒聊）" };

        private const int PruneAt = 512;

        // ---------- settings (<Speech>) ----------

        public static bool Enabled = true;
        public static SpeechLevel Level = SpeechLevel.Chatty;
        /// <summary>Multiplies every line's own cooldown.</summary>
        public static float CooldownScale = 1f;
        /// <summary>Every line said also goes to the console ([CWP 對話]).</summary>
        public static bool LogLines = true;
        public static HashSet<Topic> Muted = new HashSet<Topic>();
        /// <summary>Vanilla ids (prefixes, with the patient's name) every bot says in turn: once for the crew per <see cref="CrewLineHold"/>.</summary>
        public const string CrewDefault = "notreatableafflictions,foundwoundedtarget,foundunconscioustarget,listrequiredtreatments,targethealed,cannottreatpatient";
        public static Identifier[] CrewLines = Array.Empty<Identifier>();
        public static float CrewLineHold = 120f;
        /// <summary>
        /// Vanilla noise every gunner, welder and diver repeats on their own cooldown ("Firing!", "New target spotted!",
        /// "Target down!", the sonar's clock bearings, "All leaks fixed", "Swapping the oxygen tank"): one line per id
        /// prefix for the whole crew, then quiet for its hold (<see cref="QuietHold"/> unless given as id:seconds).
        /// </summary>
        public const string QuietDefault = "fireturret,newtargetspotted,identifiedtargetspotted,unidentifiedtargetspotted,killedtarget," +
            "sonartarget,leaksfixed,swappingoxygentank,getdivinggear";
        public static (Identifier Prefix, float Hold)[] QuietLines = Array.Empty<(Identifier, float)>();
        public static float QuietHold = 45f;

        // ---------- state ----------

        private sealed class Line
        {
            public Character Bot;
            public Talk Kind;
            public Topic Topic;
            public string Text;
            public Identifier Key;
            public ChatMessageType? Type;
            public bool Crew;
            public bool Fresh;
            /// <summary>2.25.2: for this player's ears only (null: everyone who hears it).</summary>
            public Character To;
            public Func<bool> Wanted;
            public double Asked;
            public double At;
            public double CooldownUntil;
            public string EventKey;
            public Line Reservation;
            public int Waiting;
        }

        private static List<Line> queue => Mine.queue;
        /// <summary>Until when a line id is on cooldown, per bot and crew-wide.</summary>
        private static Dictionary<(Character, Identifier), double> botUntil => Mine.botUntil;
        private static Dictionary<Identifier, double> crewUntil => Mine.crewUntil;
        /// <summary>When a bot may say its next report or chatter.</summary>
        private static Dictionary<Character, double> botFree => Mine.botFree;
        private static ref double crewFree => ref Mine.crewFree;
        private static ref double chatterFree => ref Mine.chatterFree;
        private static int[] said => Mine.said;
        private static int[] topicSaid => Mine.topicSaid;
        private static ref int mutedRepeat => ref Mine.mutedRepeat;
        private static ref int mutedBusy => ref Mine.mutedBusy;
        private static ref int mutedLevel => ref Mine.mutedLevel;
        private static ref int mutedTopic => ref Mine.mutedTopic;
        private static ref int mutedStale => ref Mine.mutedStale;
        private static ref int mutedVanilla => ref Mine.mutedVanilla;
        /// <summary>When a crew-wide vanilla line (by its full id, e.g. per patient) was last let through.</summary>
        private static Dictionary<Identifier, double> crewLineSaid => Mine.crewLineSaid;
        /// <summary>When a quiet vanilla line (by its prefix: every "killedtarget…" is one) was last let through.</summary>
        private static Dictionary<Identifier, double> quietSaid => Mine.quietSaid;
        private static ref int mutedQuiet => ref Mine.mutedQuiet;
        /// <summary>Our own lines going out (not subject to the vanilla dedupe).</summary>
        private static ref bool sending => ref Mine.sending;

        /// <summary>&lt;Speech&gt; in priorities.xml.</summary>
        public static void Load(SectionReader r)
        {
            Enabled = r.Bool("enabled", true);
            ApproachEnabled = r.Bool("approach", true);
            Level = SpeechLevel.Chatty;
            string level = r.Text("level");
            if (!string.IsNullOrEmpty(level))
            {
                if (IsWord(level) && Enum.TryParse(level, ignoreCase: true, out SpeechLevel parsed)) { Level = parsed; }
                else { r.Warn($"Speech：未知的 level=\"{level}\"（可用 off, quiet, normal, chatty），改用 chatty"); }
            }
            CooldownScale = r.Float("cooldown", 1f, 0.25f, 10f);
            Policy.BotGap = r.Float("perbot", 6f, 0f, 120f);
            Policy.CrewGap = r.Float("crew", 2f, 0f, 60f);
            Policy.ChatterGap = r.Float("chatter", 30f, 0f, 600f);
            LogLines = r.Bool("log", true);
            var muted = new HashSet<Topic>();
            foreach (var token in (r.Text("mute") ?? "").Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string name = token.Trim();
                if (IsWord(name) && Enum.TryParse(name, ignoreCase: true, out Topic topic)) { muted.Add(topic); }
                // 2.21.1 (2e): the Chinese topic names the docs use (mute="擊殺") are accepted too.
                else if (Array.IndexOf(TopicNames, name) is int at && at >= 0) { muted.Add((Topic)at); }
                else { r.Warn($"Speech：未知的 mute 主題 \"{name}\"（可用 {string.Join(", ", Enum.GetNames(typeof(Topic)).Select(n => n.ToLowerInvariant()))}）"); }
            }
            Muted = muted;
            // crewlines="" turns it off.
            CrewLines = r.Ids("crewlines", CrewDefault);
            CrewLineHold = r.Float("crewhold", 120f, 1f, 3600f);
            OwnLines = r.Bool("ownlines", true);
            QuietHold = r.Float("quiethold", 45f, 1f, 3600f);
            var quiet = new List<(Identifier, float)>();
            // quietlines="" lets every vanilla line through again.
            foreach (var token in (r.Text("quietlines") ?? QuietDefault).Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = token.Split(':');
                float hold = QuietHold;
                if (parts.Length > 2 || parts[0].Length == 0 ||
                    (parts.Length == 2 && !float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hold)))
                {
                    r.Warn($"Speech：quietlines 的「{token}」看不懂（格式：識別碼 或 識別碼:秒數）");
                    continue;
                }
                quiet.Add((parts[0].ToIdentifier(), MathHelper.Clamp(hold, 1f, 3600f)));
            }
            QuietLines = quiet.ToArray();
            // 2.24.0: every player reads the crew in his own language (false: all in the server's). Its language="…" is retired: one
            // choice, the player's own, rules the lines, the settings window and F3 (Languages). An old value is dropped, not taken
            // over: it ruled the crew's lines only, and nobody who set it asked for F3 and the window in that language.
            PlayerLanguages.PerPlayer = r.Bool("perplayer", true);
            r.RetireWith("language", "<Speech language> 已移除，不再讀取：每個人用自己的語言（設定視窗最上面的 Language / 語言，或聊天打 !lang）");
            Lines.Forget();
        }

        /// <summary>Names only (Enum.TryParse also takes numbers and comma lists).</summary>
        private static bool IsWord(string s) => s.Length > 0 && s.All(char.IsLetter);

        /// <summary>A bot that can say something right now: awake, not paralysed or knocked down, not mute.</summary>
        internal static bool CanSpeak(Character c) =>
            c != null && !c.Removed && !c.IsDead && c.IsBot && c.OnOurTeam() && !c.IsIncapacitated && c.SpeechImpediment < 100f;

        /// <summary>
        /// Says <paramref name="text"/> if the level, the mute list, the cooldown and the gaps allow it; true if it was said
        /// or queued. <paramref name="id"/>: the line's id for its cooldown (vanilla ids keep vanilla's own line from repeating
        /// too); <paramref name="crew"/>: the cooldown holds for everyone (a warning about one monster, one shortage);
        /// <paramref name="fresh"/>: a report that only means something right now waits at most a few seconds.
        /// </summary>
        internal static bool Say(Character bot, Talk kind, Topic topic, string text, string id, float cooldown = 30f,
            float delay = 0f, ChatMessageType? type = ChatMessageType.Radio, bool crew = false, bool fresh = false)
        {
            try { return SayLine(bot, kind, topic, text, id, cooldown, delay, type, crew, fresh, null, default); }
            catch (Exception e) { ModLog.Error("Speech.Say", e); return false; }
        }

        /// <summary>
        /// The checks in order: who can speak, level and mutes, the line's cooldown, then (2.22.2 §9.2, switch speechcaps) the
        /// event's speaker and the caps (<see cref="Admit"/>), then the gaps; a line that passes is said or queued and, with
        /// the caps on, counted against them (<see cref="Admitted"/>). A line for one player (<paramref name="to"/>, 2.25.2)
        /// isn't on the crew's radio: no cap and no gap holds it, it holds no other line back and drops none.
        /// </summary>
        private static bool SayLine(Character bot, Talk kind, Topic topic, string text, string id, float cooldown, float delay,
            ChatMessageType? type, bool crew, bool fresh, string eventKey, Stake stake, Character to = null, Func<bool> wanted = null)
        {
            if (string.IsNullOrEmpty(text) || !Config.IsAuthority || !MaySay(bot)) { return false; }
            if (!Enabled || !Allows(kind)) { mutedLevel++; return false; }
            if (Muted.Contains(topic)) { mutedTopic++; return false; }
            double now = GameClock.Now;
            var key = string.IsNullOrEmpty(id) ? Identifier.Empty : id.ToIdentifier();
            double hold = Math.Max(0f, cooldown) * CooldownScale;
            if (!key.IsEmpty && hold > 0)
            {
                if ((botUntil.TryGetValue((bot, key), out double until) && now < until) ||
                    (crew && crewUntil.TryGetValue(key, out until) && now < until))
                {
                    mutedRepeat++;
                    return false;
                }
            }
            var gate = Admit(bot, kind, topic, text, id, eventKey, stake, to != null, now, out string evKey, out int exempt);
            if (gate > Gate.Exempt)
            {
                // A queued speaker may still be interrupted. Leave an alternate free to retry.
                if (gate == Gate.Same && events.TryGetValue(evKey, out var owner) && owner.Pending != null) { return false; }
                // Dropped by the limits: the line waits out its own cooldown, so a caller that asks every tick isn't counted every tick.
                if (!key.IsEmpty && hold > 0) { Prune(now); botUntil[(bot, key)] = now + hold; }
                return false;
            }
            double at = now + Math.Max(0f, delay);
            if (to == null && kind >= Talk.Report)
            {
                double slot = Math.Max(at, crewFree);
                if (botFree.TryGetValue(bot, out double free)) { slot = Math.Max(slot, free); }
                if (kind == Talk.Chatter) { slot = Math.Max(slot, chatterFree); }
                if (slot - at > Policy.WaitOf(kind, fresh)) { mutedBusy++; return false; }
                at = slot;
                crewFree = at + Policy.CrewGap;
                botFree[bot] = at + Policy.BotGap;
                if (kind == Talk.Chatter) { chatterFree = at + Policy.ChatterGap; }
            }
            else if (to == null)
            {
                // "Cover me, I'm going in" mustn't come out after "it's too close, I'm backing off" (one-off status lines stay).
                queue.RemoveAll(l => l.Bot == bot && l.Topic == topic && l.Fresh && Discard(l));
            }
            if (!key.IsEmpty && hold > 0)
            {
                Prune(now);
                botUntil[(bot, key)] = now + hold;
                if (crew) { crewUntil[key] = now + hold; }
            }
            var line = new Line { Bot = bot, Kind = kind, Topic = topic, Text = text, Key = key, Type = type, Crew = crew, Fresh = fresh, To = to, Wanted = wanted, Asked = now, At = at };
            if (hold > 0) { line.CooldownUntil = now + hold; }
            Admitted(gate, exempt, line, evKey, now);
            if (at - now < 0.05) { Send(line, now); }
            else { queue.Add(line); }
            return true;
        }

        /// <summary>
        /// 2.21.0: a player's order can be acknowledged by CWP right now: speech on (not level off) and the bot able to speak.
        /// The acknowledgement ignores the level's kinds, the topic mutes (mute="mind" mutes flavour, never this) and the queue.
        /// </summary>
        internal static bool CanAckNow(Character bot) => Config.IsAuthority && Enabled && Level != SpeechLevel.Off && CanSpeak(bot);

        /// <summary>
        /// 2.21.0: says an order acknowledgement at once, as vanilla does (no id, the radio if the bot has one, 1 s delay);
        /// false when it can't be said now (the caller then lets vanilla's own line out).
        /// </summary>
        internal static bool Ack(Character bot, string text)
        {
            try
            {
                if (string.IsNullOrEmpty(text) || !CanAckNow(bot)) { return false; }
                sending = true;
                try { bot.Speak(SpokenLines.Out(bot, text), null, 1f, Identifier.Empty, 0f); }
                finally { sending = false; }
                said[(int)Talk.Report]++;
                topicSaid[(int)Topic.Mind]++;
                CountReply();
                if (LogLines) { Log.Detail(LogArea.Comms, $"[CWP 對話] {bot.Name}（回覆命令・{TopicNames[(int)Topic.Mind]}）：{text}", Color.LightGray); }
                return true;
            }
            catch (Exception e) { ModLog.Error("Speech.Ack", e); return false; }
        }

        /// <summary>Says the queued lines whose time has come (from every bot's objective sort, a few times a second).</summary>
        public static void Flush()
        {
            FollowTalk?.Invoke();
            if (queue.Count == 0) { return; }
            double now = GameClock.Now;
            for (int i = 0; i < queue.Count; i++)
            {
                var line = queue[i];
                if (now < line.At) { continue; }
                queue.RemoveAt(i--);
                bool mute = !MaySay(line.Bot);
                // 2.26.0: small talk is asked about the crisis when it is accepted (Admit) and may wait 8 s: on 12-23 "I put the
                // magazine into the cabinet" came out between "battle stations" and the alarm. What one player is told is no radio talk.
                if (mute || (line.Kind == Talk.Chatter && line.To == null && Policy.Caps && Policy.InCrisis))
                {
                    // Not said, so the caller may say it again later.
                    if (mute) { mutedStale++; }
                    else { droppedChatter++; }
                    Discard(line);
                    continue;
                }
                Send(line, now);
            }
        }

        private static void Deliver(Line line, double now)
        {
            // Our own cooldown decides; vanilla gets the id (its own lines with that id wait) but no cooldown of its own.
            // 2.23.1: a line still written in Traditional Chinese at its call is said in the speech language (PhraseBook.Said).
            string text = line.Text;
            if (line.To != null && !Players.Present(line.To)) { Discard(line); return; }
            bool privateLine = line.To != null && GameMain.NetworkMember != null;
            if (privateLine)
            {
                if (!Compat.Voice(line.Bot, line.To, text))
                {
                    Compat.DirectMessage(Compat.ClientOf(line.To), text);
                }
            }
            else
            {
                text = SpokenLines.Out(line.Bot, line.Text);
                sending = true;
                try { line.Bot.Speak(text, line.Type, 0f, line.Key, 0f); }
                finally { sending = false; }
            }
            FinishEvent(line, sent: true);
            said[(int)line.Kind]++;
            topicSaid[(int)line.Topic]++;
            if (!LogLines) { return; }
            string late = now - line.Asked >= 0.5 ? $"（等了 {now - line.Asked:0} 秒）" : "";
            Log.Detail(LogArea.Comms, $"[CWP 對話] {line.Bot.Name}（{TalkNames[(int)line.Kind]}・{TopicNames[(int)line.Topic]}）{(line.To != null ? $"→ {line.To.Name}" : "")}{late}：{text}", Color.LightGray);
        }

        /// <summary>A one-off line about a state that ended: it may be said again as soon as the state comes back.</summary>
        internal static void Forget(string id)
        {
            var key = id.ToIdentifier();
            crewUntil.Remove(key);
            foreach (var k in botUntil.Keys.Where(k => k.Item2 == key).ToList()) { botUntil.Remove(k); }
        }

        /// <summary>2.26.0: what the lines with this id were about is over: those still waiting for their turn aren't said (a request the player dropped).</summary>
        internal static void Unsay(string id)
        {
            var key = id.ToIdentifier();
            mutedStale += queue.RemoveAll(l => l.Key == key && Discard(l));
        }

        private static bool Allows(Talk kind) => Level switch
        {
            SpeechLevel.Off => false,
            SpeechLevel.Quiet => kind <= Talk.Help,
            SpeechLevel.Normal => kind <= Talk.Report,
            _ => true
        };

        private static void Prune(double now)
        {
            if (botUntil.Count > PruneAt)
            {
                foreach (var k in botUntil.Where(p => p.Value <= now || p.Key.Item1.Removed).Select(p => p.Key).ToList()) { botUntil.Remove(k); }
            }
            if (crewUntil.Count > PruneAt)
            {
                foreach (var k in crewUntil.Where(p => p.Value <= now).Select(p => p.Key).ToList()) { crewUntil.Remove(k); }
            }
            if (botFree.Count > 64)
            {
                foreach (var k in botFree.Where(p => p.Key.Removed || p.Value <= now).Select(p => p.Key).ToList()) { botFree.Remove(k); }
            }
        }

        /// <summary>
        /// Someone to say a crew-wide line: a bot that can talk and may (<paramref name="eligible"/>, else on or docked to the
        /// main sub; life-tier lines pass <see cref="HomeScope.Available"/>, so a bot left in our station speaks when the sub
        /// is away), those matching <paramref name="prefer"/> first, then those with a working radio, then the captain.
        /// </summary>
        internal static Character Anyone(Func<Character, bool> prefer = null, Func<Character, bool> eligible = null) =>
            Character.CharacterList
                .Where(c => CanSpeak(c) && (eligible ?? WorldState.IsAvailable)(c))
                .OrderByDescending(c => prefer != null && prefer(c))
                .ThenByDescending(c => ChatMessage.CanUseRadio(c, out _))
                .ThenByDescending(c => c.Info?.Job?.Prefab?.Identifier == "captain")
                .FirstOrDefault();

        internal static bool IsJob(Character c, string job) => c.Info?.Job?.Prefab?.Identifier == job;

        /// <summary>Display names of item ids or tags ("bandage/plastiseal"), for a line about what's missing.</summary>
        internal static string Names(IEnumerable<Identifier> ids) =>
            string.Join("/", ids.Select(id => ItemPrefab.Prefabs.TryGet(id, out ItemPrefab p) ? p.Name.Value
                : ItemPrefab.Prefabs.FirstOrDefault(x => x.Tags.Contains(id))?.Name.Value ?? id.Value).Distinct().Take(3));
    }
}
