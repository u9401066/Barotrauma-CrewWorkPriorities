using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The close combat settings.</summary>
    internal static partial class CloseCombat
    {
        /// <summary>
        /// &lt;CloseCombat&gt;: hold swings/shots while a crewmate is in the way, limit melee bots per enemy, hold fire that
        /// can't land (rearaid on the same element: <see cref="RearAid.Settings"/>).
        /// </summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Warn = true;
            /// <summary>Melee bots per enemy (0 = no limit).</summary>
            public static int MeleeSlots = 1;
            public static float FriendlyRisk = 0.05f;
            /// <summary>The accepted chance per second of hitting a player (0: never with a player in the cone).</summary>
            public static float PlayerRisk;
            /// <summary>No chance is taken with a crewmate this close to the muzzle (px).</summary>
            public static float CloseRange = 300f;
            /// <summary>Rounds fired by the held Shoot key are checked too, and a held key without a fight fires nothing.</summary>
            public static bool Gate = true;
            /// <summary>Fire only when the shot is likely to land, and automatic weapons in bursts.</summary>
            public static bool Discipline = true;
            /// <summary>The least share of the cone that has to land on the enemy (0 to 1).</summary>
            public static float MinHit = 0.15f;
            /// <summary>Bot gunners hold a turret's fire while one of ours out in the water is this close to the line or the landing point (px; 0: vanilla).</summary>
            public static float TurretMargin = 250f;
            public static bool PierceFriends = true;
            /// <summary>Hold fire unless the round can land: "outside" (bot or enemy in open water), "all", "off".</summary>
            public static string FireLine = "outside";
            /// <summary>Bots firing at one hostile inside the sub at a time (0 = no limit); the one it is on always may.</summary>
            public static int RoomShooters = 2;
            /// <summary>This many of the crew in the shooter's and the hostile's rooms are a crowd (0 = never): the stricter rules below.</summary>
            public static int CrowdAt = 3;
            /// <summary>In a crowd: the accepted chance per second of a wasted round on a crewmate (rounds through a crewmate aren't accepted there).</summary>
            public static float CrowdRisk = 0.02f;
            /// <summary>A repair tool isn't a weapon while a crewmate shares the room.</summary>
            public static bool ToolsDown = true;
            /// <summary>2.21.2: never fire past a crewmate wrapped up with the target or within 3 m in front of the muzzle (false: 2.21.1).</summary>
            public static bool TooClose = true;
            /// <summary>B1 (2.26.0): an armed guest aboard holds his fire for a crewmate in the line or the blast (CloseCombat.Guests.cs; false: vanilla's one ray).</summary>
            public static bool Guests = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Warn = r.Bool("warn", true);
                MeleeSlots = r.Int("meleeslots", 1, 0, 5);
                FriendlyRisk = r.Float("risk", 0.05f, 0f, 1f);
                PlayerRisk = r.Float("playerrisk", 0f, 0f, 1f);
                CloseRange = r.Float("closerange", 300f, 0f, 2000f);
                Gate = r.Bool("gate", true);
                Discipline = r.Bool("discipline", true);
                MinHit = r.Float("minhit", 0.15f, 0f, 1f);
                TurretMargin = r.Float("turretmargin", 250f, 0f, 2000f);
                PierceFriends = r.Bool("pierce", true);
                FireLine = r.Choice("fireline", "outside", "outside", "all", "off");
                RoomShooters = r.Int("roomshooters", 2, 0, 5);
                CrowdAt = r.Int("crowd", 3, 0, 10);
                CrowdRisk = r.Float("crowdrisk", 0.02f, 0f, 1f);
                ToolsDown = r.Bool("toolsdown", true);
                TooClose = r.Bool("tooclose", true);
                Guests = r.Bool("guests", true);
                RearAid.Settings.Enabled = r.Bool("rearaid", true);
            }
        }
    }
}
