// 2.25.1 (several players): the news goes out once per party, not once per player. Players who are out together (Party), those in
// our station and those on the sub are one listener each: one line with their names. "Calm again" names everyone it is for
// (before, its cooldown let only the first of them hear it).
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The sub alert by groups of players (2.25.1).</summary>
    internal static partial class SubAlert
    {
        /// <summary>One player who has news now: what he heard last, how serious it is for him, and where he is.</summary>
        private readonly struct Listener
        {
            /// <summary>The player.</summary>
            public readonly Character Player;
            /// <summary>What he was told last (null: nothing yet).</summary>
            public readonly Said Last;
            /// <summary>How serious the news is for him.</summary>
            public readonly int Level;
            /// <summary>Where he is.</summary>
            public readonly Place Watch;

            /// <summary>Builds a listener.</summary>
            public Listener(Character player, Said last, int level, Place watch)
            {
                Player = player;
                Last = last;
                Level = level;
                Watch = watch;
            }
        }

        /// <summary>This pass's listeners with news, and those for whom it is calm again (scratch).</summary>
        private static readonly List<Listener> listeners = new List<Listener>();
        /// <summary>For whom it is calm again: the player, and whether it is about the sub (else our station).</summary>
        private static readonly List<(Character Player, bool AboutSub)> calmed = new List<(Character, bool)>();

        /// <summary>The listeners as groups: those away by party, the others by place.</summary>
        private static IEnumerable<List<Listener>> Groups()
        {
            var away = listeners.Where(l => l.Watch == Place.Away).ToList();
            foreach (var party in Party.Of(away.ConvertAll(l => l.Player))) { yield return away.Where(l => party.Contains(l.Player)).ToList(); }
            foreach (var place in listeners.Where(l => l.Watch != Place.Away).GroupBy(l => l.Watch)) { yield return place.ToList(); }
        }

        /// <summary>One group's news: said when it is due for one of them (worse, or a while ago), then counted as heard by all.</summary>
        private static void Report(List<Listener> group, List<string> parts, List<Fact> facts, double now)
        {
            string text = string.Join("、", parts);
            foreach (var l in group) { if (l.Last != null) { l.Last.QuietSince = double.NaN; } }
            if (!group.Any(l => Due(l, text, now))) { return; }
            var watch = group[0].Watch;
            bool aboutSub = watch != Place.OnSub;
            int level = group.Max(l => l.Level);
            foreach (var l in group) { said[l.Player] = new Said { Level = l.Level, Time = now, Text = text, Sub = aboutSub }; }
            var people = group.ConvertAll(l => l.Player);
            var speaker = Speaker(people);
            bool escort = speaker != null && people.Contains(Escort.Of(speaker)?.Charge);
            string tail = !aboutSub ? "那邊有人，過去幫忙！" : level >= 2 ? (escort ? "我們快回船！" : "快回船！") : "";
            string line = PhraseBook.Text($"{Party.Names(people)}，{(aboutSub ? "船上" : "哨站")}{text}！{tail}");
            // alerttell: the news goes out on the speaker's radio whether or not its chat line shows (<Speech mute="船況">, talk
            // off or a gap only hide the words from the player): the crew learns the same as with the line said.
            bool spoken = speaker != null && Speak(speaker, Talk.Alert, line, "cwpawayalert", 0f);
            if (speaker != null && (spoken || Speech.CanSpeak(speaker))) { Told(speaker, facts, now, muted: !spoken); }
            string at = watch == Place.Away ? "在外面" : watch == Place.InStation ? "在哨站" : "在船上";
            Log.Line($"[CWP 船況] → {string.Join("、", people.Select(p => p.Name))}（{at}）：{(aboutSub ? "" : "哨站")}{text}{(level >= 2 && aboutSub ? "｜叫回船" : "")}（{speaker?.Name ?? "沒有能通話的船員"}）",
                level >= 2 ? Color.Orange : Color.LightBlue);
        }

        /// <summary>
        /// The news is due for this listener: worse than what he heard last (a dip and back within the quiet time doesn't count),
        /// or he heard it a while ago and it is serious or has changed.
        /// </summary>
        private static bool Due(Listener l, string text, double now)
        {
            if (l.Last == null || l.Level > l.Last.Level) { return true; }
            return now - l.Last.Time >= (l.Level >= 2 ? RepeatUrgent : RepeatWarn) && (text != l.Last.Text || l.Level >= 2);
        }

        /// <summary>"Calm again", once for everyone it is for (about the sub, about our station).</summary>
        private static void SayCalm()
        {
            foreach (var about in calmed.GroupBy(c => c.AboutSub))
            {
                var people = about.Select(c => c.Player).ToList();
                string where = about.Key ? "船上" : "哨站";
                if (Speaker(people) is Character speaker) { Speak(speaker, Talk.Report, PhraseBook.Text($"{Party.Names(people)}，{where}的狀況穩定下來了。"), "cwpawayok", 30f); }
                Log.Line($"[CWP 船況] → {string.Join("、", people.Select(p => p.Name))}：{where}的狀況穩定下來了", Color.LightGreen);
            }
        }

        /// <summary>Who speaks to them: an escort out with one of them, else a conscious crewmate whose radio works.</summary>
        private static Character Speaker(List<Character> people)
        {
            foreach (var p in people)
            {
                if (Escort.TeamOf(p).Select(e => e.character).FirstOrDefault(c => !c.IsIncapacitated) is Character escort) { return escort; }
            }
            return Speaker(people[0]);
        }
    }
}
