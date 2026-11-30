using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>How much a line matters; the speech level decides which kinds are said.</summary>
    internal enum Talk
    {
        /// <summary>Danger to someone: contacts, husks, a crewmate in the line of fire, a flood. Never held back by the gaps.</summary>
        Alert,
        /// <summary>Asking for help or supplies: stuck, out of air, no suit, locked weapons. Never held back by the gaps.</summary>
        Help,
        /// <summary>What a bot does that the others should know: manning a turret, crafting a cure, bringing someone back.</summary>
        Report,
        /// <summary>Routine work: tidying up, changing clothes, merging ammo, taking a watch.</summary>
        Chatter,
    }

    /// <summary>What a line is about: muted one by one with &lt;Speech mute&gt;, counted in cwp_status.</summary>
    internal enum Topic
    {
        Contact, Gunnery, Ammo, AmmoStock, FireLine, FriendlyFire, Armory, Husk, Antibiotics, Escort, SubAlert,
        SelfRescue, Buddy, Rescue, Medic, Damage, Foam, Diving, Outfit, Tidy, SelfAid, Return, Work,
        Passenger, Teamwork, Readiness, Helm, Doors, Kill,
    }

    internal enum SpeechLevel { Off, Quiet, Normal, Chatty }

    /// <summary>
    /// The one way CWP bots talk. Every line has a kind (<see cref="Talk"/>) and a topic (<see cref="Topic"/>):
    /// the level and the mute list decide whether it's said, its cooldown keeps it from repeating (per bot, or crew-wide
    /// for lines about one shared thing), and reports and chatter wait their turn in our own queue so the radio isn't
    /// flooded: a gap per bot and crew-wide, a longer one for chatter. A report waits up to <see cref="MaxWait"/>
    /// (one-off status lines aren't lost in a burst), one that only means something right now ("fresh": "I'm going to
    /// the turret") and chatter up to <see cref="FreshWait"/>; longer than that it isn't said. Alerts and calls for help
    /// go out at once and drop the same bot's queued fresh lines on that topic (they'd come out stale, after the alert).
    /// A queued line is only said if the bot can still talk then. Lines go out through <see cref="Character.Speak"/>
    /// with their id, so vanilla's own lines with that id still wait.
    /// </summary>
    internal static class Speech
    {
        private static readonly string[] TalkNames = { "警告", "求援", "回報", "閒聊" };
        private static readonly string[] TopicNames =
        {
            "敵蹤", "砲位", "送彈", "彈藥庫存", "射線", "友傷", "配槍", "畫皮", "抗生素", "陪同", "船況",
            "自救", "互助", "救援", "救護", "損管", "泡沫", "潛水裝", "換裝", "收納", "自我照護", "回船", "工作",
            "乘客", "協作", "整備", "掌舵", "水密門", "擊殺",
        };
        private static readonly string[] LevelNames = { "關閉", "安靜（只有警告、求援）", "一般（警告、求援、回報）", "多話（含閒聊）" };

        /// <summary>How long a report waits for its turn at most.</summary>
        private const double MaxWait = 30.0;
        /// <summary>How long chatter and "fresh" reports wait at most.</summary>
        private const double FreshWait = 8.0;
        private const int PruneAt = 512;

        // ---------- settings (<Speech>) ----------

        public static bool Enabled = true;
        public static SpeechLevel Level = SpeechLevel.Chatty;
        /// <summary>Multiplies every line's own cooldown.</summary>
        public static float CooldownScale = 1f;
        /// <summary>Seconds between one bot's reports/chatter.</summary>
        public static float BotGap = 6f;
        /// <summary>Seconds between anyone's reports/chatter.</summary>
        public static float CrewGap = 2f;
        /// <summary>Seconds between anyone's chatter.</summary>
        public static float ChatterGap = 30f;
        /// <summary>Every line said also goes to the console ([CWP 對話]).</summary>
        public static bool LogLines = true;
        public static HashSet<Topic> Muted = new HashSet<Topic>();
        /// <summary>
        /// Vanilla line ids (prefixes) every bot says about the same thing, each once per target ("X's injuries are minor,
        /// not worth the medicine"): said once for the whole crew, then quiet for <see cref="CrewLineHold"/> seconds.
        /// </summary>
        public static Identifier[] CrewLines = { "notreatableafflictions".ToIdentifier() };
        private const float CrewLineHold = 60f;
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
            public double Asked;
            public double At;
        }

        private static readonly List<Line> queue = new List<Line>();
        /// <summary>Until when a line id is on cooldown, per bot and crew-wide.</summary>
        private static readonly Dictionary<(Character, Identifier), double> botUntil = new Dictionary<(Character, Identifier), double>();
        private static readonly Dictionary<Identifier, double> crewUntil = new Dictionary<Identifier, double>();
        /// <summary>When a bot may say its next report or chatter.</summary>
        private static readonly Dictionary<Character, double> botFree = new Dictionary<Character, double>();
        private static double crewFree, chatterFree;
        private static readonly int[] said = new int[4];
        private static readonly int[] topicSaid = new int[Enum.GetValues(typeof(Topic)).Length];
        private static int mutedRepeat, mutedBusy, mutedLevel, mutedTopic, mutedStale, mutedVanilla;
        /// <summary>When a crew-wide vanilla line (by its full id, e.g. per patient) was last let through.</summary>
        private static readonly Dictionary<Identifier, double> crewLineSaid = new Dictionary<Identifier, double>();
        /// <summary>When a quiet vanilla line (by its prefix: every "killedtarget…" is one) was last let through.</summary>
        private static readonly Dictionary<Identifier, double> quietSaid = new Dictionary<Identifier, double>();
        private static int mutedQuiet;
        /// <summary>Our own lines going out (not subject to the vanilla dedupe).</summary>
        private static bool sending;

        public static void Reset()
        {
            queue.Clear();
            botUntil.Clear();
            crewUntil.Clear();
            botFree.Clear();
            crewFree = chatterFree = 0;
            Array.Clear(said, 0, said.Length);
            Array.Clear(topicSaid, 0, topicSaid.Length);
            mutedRepeat = mutedBusy = mutedLevel = mutedTopic = mutedStale = mutedVanilla = mutedQuiet = 0;
            crewLineSaid.Clear();
            quietSaid.Clear();
        }

        /// <summary>&lt;Speech&gt; in priorities.xml.</summary>
        public static void Load(SectionReader r)
        {
            Enabled = r.Bool("enabled", true);
            Level = SpeechLevel.Chatty;
            string level = r.Text("level");
            if (!string.IsNullOrEmpty(level))
            {
                if (IsWord(level) && Enum.TryParse(level, ignoreCase: true, out SpeechLevel parsed)) { Level = parsed; }
                else { r.Warn($"Speech：未知的 level=\"{level}\"（可用 off, quiet, normal, chatty），改用 chatty"); }
            }
            CooldownScale = r.Float("cooldown", 1f, 0.25f, 10f);
            BotGap = r.Float("perbot", 6f, 0f, 120f);
            CrewGap = r.Float("crew", 2f, 0f, 60f);
            ChatterGap = r.Float("chatter", 30f, 0f, 600f);
            LogLines = r.Bool("log", true);
            var muted = new HashSet<Topic>();
            foreach (var token in (r.Text("mute") ?? "").Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string name = token.Trim();
                if (IsWord(name) && Enum.TryParse(name, ignoreCase: true, out Topic topic)) { muted.Add(topic); }
                else { r.Warn($"Speech：未知的 mute 主題 \"{name}\"（可用 {string.Join(", ", Enum.GetNames(typeof(Topic)).Select(n => n.ToLowerInvariant()))}）"); }
            }
            Muted = muted;
            // crewlines="" turns it off.
            CrewLines = r.Ids("crewlines", "notreatableafflictions");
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
        }

        /// <summary>
        /// Character.Speak prefix: a vanilla line on the crew-wide list goes out once for everyone ("X's injuries are
        /// minor" from every bot in turn otherwise); a quiet line once per prefix and hold for the whole crew; our own
        /// lines and anything else pass.
        /// </summary>
        public static bool VanillaSpeakPrefix(Character __instance, string message, Identifier identifier)
        {
            try
            {
                if (sending || identifier.IsEmpty || string.IsNullOrEmpty(message) || !Config.IsAuthority) { return true; }
                if (__instance == null || !__instance.IsBot || !__instance.IsOnPlayerTeam || __instance.SpeechImpediment >= 100f) { return true; }
                string id = identifier.Value;
                // Whoever made the kill says what it was and how far off.
                if (Kills.Replaces(id))
                {
                    mutedQuiet++;
                    return false;
                }
                if (CrewLines.Length == 0 && QuietLines.Length == 0) { return true; }
                double now = Timing.TotalTime;
                if (CrewLines.Any(prefix => id.StartsWith(prefix.Value, StringComparison.OrdinalIgnoreCase)))
                {
                    if (crewLineSaid.TryGetValue(identifier, out double last) && now - last < CrewLineHold * CooldownScale)
                    {
                        mutedVanilla++;
                        return false;
                    }
                    if (crewLineSaid.Count > PruneAt) { crewLineSaid.Clear(); }
                    crewLineSaid[identifier] = now;
                    return true;
                }
                foreach (var (prefix, hold) in QuietLines)
                {
                    if (!id.StartsWith(prefix.Value, StringComparison.OrdinalIgnoreCase)) { continue; }
                    if (quietSaid.TryGetValue(prefix, out double last) && now - last < hold * CooldownScale)
                    {
                        mutedQuiet++;
                        return false;
                    }
                    quietSaid[prefix] = now;
                    return true;
                }
                return true;
            }
            catch (Exception e) { Patches.Log("Speech.VanillaSpeak", e); return true; }
        }

        /// <summary>Names only (Enum.TryParse also takes numbers and comma lists).</summary>
        private static bool IsWord(string s) => s.Length > 0 && s.All(char.IsLetter);

        /// <summary>A bot that can say something right now: awake, not paralysed or knocked down, not mute.</summary>
        internal static bool CanSpeak(Character c) =>
            c != null && !c.Removed && !c.IsDead && c.IsBot && c.IsOnPlayerTeam && !c.IsIncapacitated && c.SpeechImpediment < 100f;

        /// <summary>
        /// Says <paramref name="text"/> if the level, the mute list, the cooldown and the gaps allow it; true if it was said
        /// or queued. <paramref name="id"/>: the line's id for its cooldown (vanilla ids keep vanilla's own line from repeating
        /// too); <paramref name="crew"/>: the cooldown holds for everyone (a warning about one monster, one shortage);
        /// <paramref name="fresh"/>: a report that only means something right now waits at most a few seconds.
        /// </summary>
        internal static bool Say(Character bot, Talk kind, Topic topic, string text, string id, float cooldown = 30f,
            float delay = 0f, ChatMessageType? type = ChatMessageType.Radio, bool crew = false, bool fresh = false)
        {
            try { return SayLine(bot, kind, topic, text, id, cooldown, delay, type, crew, fresh); }
            catch (Exception e) { Patches.Log("Speech.Say", e); return false; }
        }

        private static bool SayLine(Character bot, Talk kind, Topic topic, string text, string id, float cooldown, float delay,
            ChatMessageType? type, bool crew, bool fresh)
        {
            if (string.IsNullOrEmpty(text) || !Config.IsAuthority || !CanSpeak(bot)) { return false; }
            if (!Enabled || !Allows(kind)) { mutedLevel++; return false; }
            if (Muted.Contains(topic)) { mutedTopic++; return false; }
            double now = Timing.TotalTime;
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
            double at = now + Math.Max(0f, delay);
            if (kind >= Talk.Report)
            {
                double slot = Math.Max(at, crewFree);
                if (botFree.TryGetValue(bot, out double free)) { slot = Math.Max(slot, free); }
                if (kind == Talk.Chatter) { slot = Math.Max(slot, chatterFree); }
                if (slot - at > (fresh || kind == Talk.Chatter ? FreshWait : MaxWait)) { mutedBusy++; return false; }
                at = slot;
                crewFree = at + CrewGap;
                botFree[bot] = at + BotGap;
                if (kind == Talk.Chatter) { chatterFree = at + ChatterGap; }
            }
            else
            {
                // "Cover me, I'm going in" mustn't come out after "it's too close, I'm backing off" (one-off status lines stay).
                queue.RemoveAll(l => l.Bot == bot && l.Topic == topic && l.Fresh);
            }
            if (!key.IsEmpty && hold > 0)
            {
                Prune(now);
                botUntil[(bot, key)] = now + hold;
                if (crew) { crewUntil[key] = now + hold; }
            }
            var line = new Line { Bot = bot, Kind = kind, Topic = topic, Text = text, Key = key, Type = type, Crew = crew, Fresh = fresh, Asked = now, At = at };
            if (at - now < 0.05) { Send(line, now); }
            else { queue.Add(line); }
            return true;
        }

        /// <summary>Says the queued lines whose time has come (from every bot's objective sort, a few times a second).</summary>
        public static void Flush()
        {
            if (queue.Count == 0) { return; }
            double now = Timing.TotalTime;
            for (int i = 0; i < queue.Count; i++)
            {
                var line = queue[i];
                if (now < line.At) { continue; }
                queue.RemoveAt(i--);
                if (!CanSpeak(line.Bot))
                {
                    // Knocked out meanwhile: not said, so the caller may say it again later.
                    mutedStale++;
                    if (!line.Key.IsEmpty)
                    {
                        botUntil.Remove((line.Bot, line.Key));
                        if (line.Crew) { crewUntil.Remove(line.Key); }
                    }
                    continue;
                }
                Send(line, now);
            }
        }

        private static void Send(Line line, double now)
        {
            // Our own cooldown decides; vanilla gets the id (its own lines with that id wait) but no cooldown of its own.
            sending = true;
            try { line.Bot.Speak(line.Text, line.Type, 0f, line.Key, 0f); }
            finally { sending = false; }
            said[(int)line.Kind]++;
            topicSaid[(int)line.Topic]++;
            if (!LogLines) { return; }
            string late = now - line.Asked >= 0.5 ? $"（等了 {now - line.Asked:0} 秒）" : "";
            DebugConsole.NewMessage($"[CWP 對話] {line.Bot.Name}（{TalkNames[(int)line.Kind]}・{TopicNames[(int)line.Topic]}）{late}：{line.Text}", Color.LightGray);
        }

        /// <summary>A one-off line about a state that ended: it may be said again as soon as the state comes back.</summary>
        internal static void Forget(string id)
        {
            var key = id.ToIdentifier();
            crewUntil.Remove(key);
            foreach (var k in botUntil.Keys.Where(k => k.Item2 == key).ToList()) { botUntil.Remove(k); }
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
        /// Someone to say a crew-wide line: a bot that can talk and is aboard, those matching <paramref name="prefer"/>
        /// first, then those with a working radio, then the captain.
        /// </summary>
        internal static Character Anyone(Func<Character, bool> prefer = null) =>
            Character.CharacterList
                .Where(c => CanSpeak(c) && WorldState.IsAvailable(c))
                .OrderByDescending(c => prefer != null && prefer(c))
                .ThenByDescending(c => ChatMessage.CanUseRadio(c, out _))
                .ThenByDescending(c => c.Info?.Job?.Prefab?.Identifier == "captain")
                .FirstOrDefault();

        internal static bool IsJob(Character c, string job) => c.Info?.Job?.Prefab?.Identifier == job;

        /// <summary>Display names of item ids or tags ("bandage/plastiseal"), for a line about what's missing.</summary>
        internal static string Names(IEnumerable<Identifier> ids) =>
            string.Join("/", ids.Select(id => ItemPrefab.Prefabs.TryGet(id, out ItemPrefab p) ? p.Name.Value
                : ItemPrefab.Prefabs.FirstOrDefault(x => x.Tags.Contains(id))?.Name.Value ?? id.Value).Distinct().Take(3));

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
