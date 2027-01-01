using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1, what the radio net carries (&lt;KnowingFixes&gt;): a crewmate who was out (unconscious, headset off, out of
    /// range) when something went out over the radio catches up on it once its headset hears someone who knows (6a,
    /// catchup); and the sub alert, said on the radio, counts as telling (alerttell, option A): the speaker and whoever
    /// receives it learn each fact in it.
    /// </summary>
    internal static partial class Awareness
    {
        /// <summary>A catch-up within this long of being seen unconscious is a wake-up ("醒來").</summary>
        private const double WokeWithin = 30.0;
        /// <summary>The same bot's "back in range" catch-up line at most this often (seconds).</summary>
        private const double CatchUpNoteEvery = 60.0;

        /// <summary>When each crew member was last seen unconscious.</summary>
        private static Dictionary<Character, double> slept => Mine.slept;
        /// <summary>When each bot's last "back in range" catch-up line was written.</summary>
        private static Dictionary<Character, double> caughtNoted => Mine.caughtNoted;

        /// <summary>Forgets who slept and the catch-up lines.</summary>
        private static void ForgetSlept()
        {
            slept.Clear();
            caughtNoted.Clear();
        }

        /// <summary>The crew member is unconscious right now (GatherCrew).</summary>
        private static void Slept(Character c)
        {
            if (slept.Count > 64) { foreach (var gone in slept.Keys.Where(k => k.Removed || k.IsDead).ToList()) { slept.Remove(gone); } }
            slept[c] = GameClock.Now;
        }

        /// <summary>One of them is awake (not unconscious, dead or gone).</summary>
        private static bool AnyAwake(HashSet<Character> knowers)
        {
            foreach (var k in knowers)
            {
                if (!k.Removed && !k.IsDead && !k.IsUnconscious) { return true; }
            }
            return false;
        }

        /// <summary>
        /// 6a (catchup): every conscious crewmate who doesn't know an event that went out over the radio learns it when its
        /// headset receives (worn, vanilla's CanReceive: channel and range) someone who knows and can talk on the radio. One
        /// line per bot per wake-up ("[CWP 感知] Brady 醒來，從無線電得知 破洞（引擎室）、傷患 Carlton"), else at most one
        /// per minute.
        /// </summary>
        private static void CatchUp(double now)
        {
            if (radioOut.Count == 0) { return; }
            Dictionary<Character, List<Character>> hears = null;
            Dictionary<Character, List<string>> learned = null;
            foreach (var e in events.Values)
            {
                if (!e.Radioed || e.Knowers.Count == 0) { continue; }
                foreach (var c in crew)
                {
                    if (e.Knowers.Contains(c)) { continue; }
                    hears ??= new Dictionary<Character, List<Character>>();
                    if (!hears.TryGetValue(c, out var senders)) { hears[c] = senders = Senders(c); }
                    if (!AnyKnows(senders, e.Knowers)) { continue; }
                    e.Knowers.Add(c);
                    learned ??= new Dictionary<Character, List<string>>();
                    if (!learned.TryGetValue(c, out var list)) { learned[c] = list = new List<string>(); }
                    list.Add(Describe(e));
                }
            }
            if (learned == null) { return; }
            foreach (var pair in learned)
            {
                var c = pair.Key;
                Audit.Count(Audit.Mechanism.Radio, "補聽", pair.Value.Count);
                if (!c.IsBot || !Config.IsAuthority) { continue; }
                bool woke = slept.TryGetValue(c, out double at) && now - at <= WokeWithin;
                if (woke) { slept.Remove(c); }
                else if (caughtNoted.TryGetValue(c, out double last) && now - last < CatchUpNoteEvery) { continue; }
                else { caughtNoted[c] = now; }
                Log.Line($"[CWP 感知] {c.Name} {(woke ? "醒來，從無線電得知" : "回到無線電上，補聽到")} {Counted(pair.Value)}", Color.LightBlue);
            }
        }

        /// <summary>One of the senders knows it (a plain loop: this runs for every crewmate and event each second).</summary>
        private static bool AnyKnows(List<Character> senders, HashSet<Character> knowers)
        {
            foreach (var s in senders)
            {
                if (knowers.Contains(s)) { return true; }
            }
            return false;
        }

        /// <summary>The crewmates on the radio net whose radio this one's headset receives now.</summary>
        private static List<Character> Senders(Character c)
        {
            var list = new List<Character>();
            foreach (var pair in radioOut)
            {
                if (pair.Key != c && Receives(c, pair.Value)) { list.Add(pair.Key); }
            }
            return list;
        }

        /// <summary>
        /// alerttell (option A): the sub alert was said by <paramref name="speaker"/> on its radio: it and every crewmate who
        /// receives that radio (or stands within shouting distance) learn each fact (an event is made for one nobody had
        /// registered, so the board can publish the work); radioed facts are broadcast, so they reach those who come back
        /// later too. Returns how many learned something; <paramref name="told"/> is the facts in words.
        /// </summary>
        internal static int TellAlert(Character speaker, IReadOnlyList<(Kind Kind, Entity Target)> facts, out string told)
        {
            told = "";
            if (!Enabled || !CanReport(speaker) || facts == null || facts.Count == 0) { return 0; }
            if (crew.Count == 0) { GatherCrew(); }
            ChatMessage.CanUseRadio(speaker, out var radio);
            var heard = new HashSet<Character>();
            var news = new List<string>();
            foreach (var (kind, target) in facts)
            {
                if (target == null || target.Removed) { continue; }
                if (kind == Kind.Intruder && !Known(kind, target)) { continue; }
                if (!events.TryGetValue((kind, target), out var e))
                {
                    Touch(kind, target, HullOf(target), target.WorldPosition, 0f);
                    e = events[(kind, target)];
                }
                // A status relay cannot turn a mute witness's private sighting into a radio report.
                // The alert has its own casualty list, independent of witness reports.
                if (kind != Kind.Patient && !e.Broadcast && !e.Knowers.Any(CanReport)) { continue; }
                bool fresh = e.Knowers.Add(speaker);
                int n = Tell(speaker, e, radio, heard);
                if (radio != null) { e.Broadcast = e.Radioed = true; }
                if (fresh || n > 0) { news.Add(Describe(e)); }
            }
            told = Counted(news);
            return heard.Count;
        }

        /// <summary>The room an event's target is in (a breach: the room it lets water into).</summary>
        private static Hull HullOf(Entity target) => target switch
        {
            Gap gap => gap.FlowTargetHull ?? gap.linkedTo.OfType<Hull>().FirstOrDefault(),
            Hull hull => hull,
            Character c => c.CurrentHull,
            Item item => item.CurrentHull,
            _ => null,
        };
    }
}
