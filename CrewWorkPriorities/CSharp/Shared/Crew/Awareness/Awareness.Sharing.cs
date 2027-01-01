using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Telling the others, in the room or over the radio.</summary>
    internal static partial class Awareness
    {
        /// <summary>A witness can still know something even if unable to pass it on.</summary>
        internal static bool CanReport(bool unconscious, float impediment) => !unconscious && impediment < 100f;

        private static bool CanReport(Character c) => c != null && !c.Removed && !c.IsDead && CanReport(c.IsUnconscious, c.SpeechImpediment);

        /// <summary>
        /// Every finder tells those within earshot; anyone who knows and has a working radio reports it to the radio
        /// net (once per event). A crew member who only heard it shouted relays it over the radio.
        /// </summary>
        private static void Share()
        {
            var told = new Dictionary<Character, Told>();
            foreach (var (who, e, how) in finders)
            {
                if (!CanReport(who)) { continue; }
                // Goes out over the radio below.
                if (radioOut.ContainsKey(who) && !e.Broadcast) { continue; }
                var entry = Entry(told, who);
                int heard = Tell(who, e, null, entry.Heard);
                // Already announced (alarm, radio) and nobody new around: nothing to say.
                if (heard == 0 && e.Broadcast) { continue; }
                entry.News.Add(News(how, e));
                Say(who, e);
            }
            foreach (var e in events.Values)
            {
                if (e.Broadcast || e.Knowers.Count == 0) { continue; }
                Character reporter = null;
                WifiComponent radio = null;
                foreach (var (who, fe, _) in finders)
                {
                    if (fe == e && radioOut.TryGetValue(who, out radio)) { reporter = who; break; }
                }
                if (reporter == null)
                {
                    foreach (var k in e.Knowers)
                    {
                        if (radioOut.TryGetValue(k, out radio)) { reporter = k; break; }
                    }
                }
                if (reporter == null) { continue; }
                e.Broadcast = true;
                e.Radioed = true;
                var entry = Entry(told, reporter);
                entry.Radio = true;
                Tell(reporter, e, radio, entry.Heard);
                string how = finders.FirstOrDefault(f => f.Who == reporter && f.Event == e).How ?? "轉報";
                entry.News.Add(News(how, e));
                Say(reporter, e);
            }
            foreach (var pair in told)
            {
                if (pair.Value.News.Count == 0) { continue; }
                Log.Line($"[CWP] 感知：{pair.Key.Name} {Counted(pair.Value.News)} → {(pair.Value.Radio ? "無線電" : "喊話")}通報（{pair.Value.Heard.Count} 人得知）", Color.LightBlue);
            }
        }

        private static Told Entry(Dictionary<Character, Told> told, Character who)
        {
            if (!told.TryGetValue(who, out var entry)) { told[who] = entry = new Told(); }
            return entry;
        }

        private static string News(string how, Event e) => how == "自己" ? $"自己受傷（{Room(e)}）" : how + Describe(e);

        /// <summary>Crew who hear the reporter: on its radio net, or within shouting distance. Returns how many learned it.</summary>
        private static int Tell(Character reporter, Event e, WifiComponent radio, HashSet<Character> heard)
        {
            int count = 0;
            float shout = Settings.ShoutRange * Settings.ShoutRange;
            foreach (var c in crew)
            {
                if (c == reporter || e.Knowers.Contains(c)) { continue; }
                bool near = SameSub(c.Submarine, reporter.Submarine) && Vector2.DistanceSquared(c.WorldPosition, reporter.WorldPosition) <= shout;
                if (!near && (radio == null || !Receives(c, radio))) { continue; }
                e.Knowers.Add(c);
                heard.Add(c);
                count++;
            }
            return count;
        }

        /// <summary>
        /// A crew member can volunteer equipment for a need they see or receive. A distress call only
        /// needs to reach the helper, not a second working transmitter for the reply. Seeing a player
        /// reveals worn or held equipment only, and a radio is never permission to read a player's pack.
        /// </summary>
        internal static bool KnowsGearNeed(Character helper, Character other)
        {
            if (helper == null || other == null || helper == other || helper.Removed || other.Removed ||
                helper.IsDead || other.IsDead || helper.TeamID != other.TeamID) { return false; }
            if (!Enabled) { return true; }
            if (CanReport(other) && ChatMessage.CanUseRadio(other, out var radio) && Receives(helper, radio)) { return true; }
            return SeesGear(helper, other);
        }

        /// <summary>Personal gear observed directly, without opening somebody's inventory remotely.</summary>
        internal static bool SeesGear(Character observer, Character other) =>
            observer.CurrentHull != null && observer.CurrentHull == other.CurrentHull && SeesThroughWindows(observer, other);

        internal static bool Receives(Character c, WifiComponent sender)
        {
            if (c.Inventory == null) { return false; }
            foreach (var item in c.Inventory.AllItems)
            {
                var wifi = item.GetComponent<WifiComponent>();
                if (wifi != null && wifi.LinkToChat && c.HasEquippedItem(item) && wifi.CanReceive(sender)) { return true; }
            }
            return false;
        }

        /// <summary>The vanilla report (report icon + chat line); skipped if the same report is still up. The chat line is throttled.</summary>
        private static void Say(Character reporter, Event e)
        {
            if (!CanReport(reporter)) { return; }
            if (!reporter.IsBot && (GameMain.NetworkMember != null || !Settings.PlayerReports)) { return; }
            var id = ReportOrders[(int)e.Kind];
            // Out in the water there is no room for a report icon: call it in.
            if (e.Hull == null && e.Target is Character hurt)
            {
                string hurtLine = hurt == reporter ? "我在艙外受傷了，需要支援！" : $"{hurt.DisplayName} 在艙外受傷了！";
                // The player's own character (single player reports) speaks for the player, outside the bots' speech rules.
                if (reporter.IsBot) { Speech.Say(reporter, Talk.Help, Topic.Rescue, hurtLine, $"cwpoutsidehurt{hurt.ID}", 60f); }
                else { reporter.Speak(SpokenLines.Out(reporter, hurtLine), ChatMessageType.Radio, 0f, $"cwpoutsidehurt{hurt.ID}".ToIdentifier(), 60f); }
                return;
            }
            saying = true;
            try
            {
                if (id.IsEmpty)
                {
                    string text = $"{((Item)e.Target).Name}：{TextManager.Get("reactorwarningoverheating").Value.Replace('\n', ' ')}！";
                    reporter.Speak(text, ChatMessageType.Order, 0f, $"cwpoverheat{e.Target.ID}".ToIdentifier(), 30f);
                    return;
                }
                if (e.Hull == null || GameMain.GameSession?.CrewManager is not CrewManager crewManager || !OrderPrefab.Prefabs.TryGet(id, out var prefab)) { return; }
                var order = new Order(prefab, e.Hull, (e.Target as Item)?.Repairables.FirstOrDefault(), reporter);
                speaking = true;
                try
                {
                    if (!crewManager.AddOrder(order, order.FadeOutTime)) { return; }
                }
                finally { speaking = false; }
                reporter.Speak(order.GetChatMessage(string.Empty, e.Hull.DisplayName?.Value ?? string.Empty, givingOrderToSelf: false), ChatMessageType.Order);
            }
            finally { saying = false; }
        }
    }
}
