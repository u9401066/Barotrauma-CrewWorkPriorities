using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The awareness settings.</summary>
    internal static partial class Awareness
    {
        /// <summary>&lt;Awareness&gt;: what the crew knows, how it spreads, and how far apart report lines go out.</summary>
        internal static class Settings
        {
            /// <summary>The crew only acts on what someone perceived (off = everything aboard is known at once).</summary>
            public static bool Enabled = true;
            public static float HearRange = 600f;
            public static float ShoutRange = 800f;
            /// <summary>Repair skill at which a crew member senses a failing device nearby without seeing it (0 = off).</summary>
            public static float SenseSkill = 60f;
            public static float SenseRange = 1000f;
            /// <summary>Single player: the player character reports what the player sees, like the bots do.</summary>
            public static bool PlayerReports = true;
            /// <summary>A player away from the sub hears over the radio when things go wrong aboard (and to come back when serious).</summary>
            public static bool AwayAlerts = true;
            /// <summary>Crew report lines in chat: at least this many seconds apart crew-wide (0 = vanilla, no limit).</summary>
            public static float ChatInterval = 2f;
            /// <summary>The same bot reports in chat at most once per this many seconds.</summary>
            public static float ChatPerBot = 8f;
            /// <summary>
            /// 2.20.7: a player's call for first aid in a room with a passenger or dweller the crew looks after makes them a
            /// patient the crew knows of, and a medic hears of it (false: only a patient already known is passed on).
            /// </summary>
            public static bool PlayerCalls = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                HearRange = r.Float("hearing", 600f, 0f, 5000f);
                ShoutRange = r.Float("shout", 800f, 0f, 5000f);
                SenseSkill = r.Float("skill", 60f, 0f, 200f);
                SenseRange = r.Float("skillrange", 1000f, 0f, 5000f);
                PlayerReports = r.Bool("playerreports", true);
                AwayAlerts = r.Bool("awayalerts", true);
                ChatInterval = r.Float("chatinterval", 2f, 0f, 60f);
                ChatPerBot = r.Float("chatperbot", 8f, 0f, 300f);
                PlayerCalls = r.Bool("playercalls", true);
            }
        }
    }
}
