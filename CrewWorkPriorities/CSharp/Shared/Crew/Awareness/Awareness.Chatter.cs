using Barotrauma;
using Barotrauma.Networking;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Vanilla's own lines about things the crew already knows are held back.</summary>
    internal static partial class Awareness
    {
        /// <summary>
        /// Report lines of the crew (vanilla and ours): crew-wide gap, per-bot gap, no identical line twice within
        /// <see cref="RepeatLine"/>. Fire, first aid and intruder reports skip the gaps. The report icon is kept.
        /// 2.22.2 M4: called first by Speech.VanillaSpeakPrefix.
        /// </summary>
        internal static bool SpeakPrefix(Character __instance, string message, ChatMessageType? messageType)
        {
            try
            {
                if (messageType != ChatMessageType.Order || string.IsNullOrEmpty(message) || !Config.IsAuthority) { return true; }
                if (Settings.ChatInterval <= 0f && Settings.ChatPerBot <= 0f) { return true; }
                if (!(__instance.IsBot || saying) || !Sides.IsCrew(__instance)) { return true; }
                return AllowLine(__instance, message);
            }
            catch (Exception e) { ModLog.Error("Awareness.Speak", e); return true; }
        }

        private static bool AllowLine(Character who, string message)
        {
            double now = Timing.TotalTime;
            if (recentLines.TryGetValue(message, out double said) && now - said < RepeatLine) { mutedLines++; return false; }
            bool urgent = lastOrder.Giver == who && now - lastOrder.Time < 0.5 && UrgentReports.Contains(lastOrder.Order);
            if (!urgent && (now < nextLine || (nextLineBy.TryGetValue(who, out double next) && now < next))) { mutedLines++; return false; }
            nextLine = now + Settings.ChatInterval;
            nextLineBy[who] = now + Settings.ChatPerBot;
            if (recentLines.Count > 64)
            {
                oldLines.Clear();
                foreach (var pair in recentLines) { if (now - pair.Value >= RepeatLine) { oldLines.Add(pair.Key); } }
                foreach (var line in oldLines) { recentLines.Remove(line); }
            }
            recentLines[message] = now;
            return true;
        }

        /// <summary>The room's name, "哨站" in front for a room of our station.</summary>
        private static string Room(Event e) =>
            e.Hull == null ? "艙外" : (HomeScope.PlaceOf(e.Hull.Submarine) == HomePlace.Station ? "哨站" : "") + (e.Hull.DisplayName?.Value ?? "");

        private static string Describe(Event e)
        {
            string room = Room(e);
            return e.Kind switch
            {
                Kind.Device => $"{((Item)e.Target).Name}（{room}）",
                Kind.Patient or Kind.Intruder => $"{KindNames[(int)e.Kind]} {((Character)e.Target).DisplayName}（{room}）",
                Kind.Overheat => $"{((Item)e.Target).Name}過熱",
                _ => $"{room}{KindNames[(int)e.Kind]}",
            };
        }
    }
}
