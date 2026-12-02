using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A player away from the sub (in the water, a wreck, a ruin) hears nothing specific when things go wrong aboard:
    /// the crew's reports are scattered chat lines. Now a crewmate radios them a summary — boarders, breaches and
    /// flooding, fire, crew down, husk infections, no power — as soon as it starts or gets worse (and again every
    /// minute while it's serious, every two otherwise), with "come back" when it's serious. The escort out with them
    /// says it if there is one, else whoever aboard has a working radio.
    /// </summary>
    internal static class SubAlert
    {
        internal static Module Register() => new Module("船況通報") { Tick = (m, c) => Update(), Reset = Reset };

        private const double Interval = 2.0;
        private const double RepeatUrgent = 60.0;
        private const double RepeatWarn = 120.0;
        private const float InfectedShown = 5f;

        private sealed class Said
        {
            public int Level;
            public double Time;
            public string Text;
            /// <summary>Since when nothing has been wrong (NaN while something is).</summary>
            public double QuietSince = double.NaN;
        }

        /// <summary>Quiet this long before "it's calm again" (boarders hop between rooms, infections hover around a value).</summary>
        private const double QuietFor = 20.0;

        private static readonly Dictionary<Character, Said> said = new Dictionary<Character, Said>();
        private static double nextUpdate;

        public static void Reset()
        {
            said.Clear();
            nextUpdate = 0.0;
        }

        public static void Update()
        {
            if (!Config.IsAuthority || !Config.Enabled || !Awareness.Settings.AwayAlerts) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + Interval;
            var mainSub = Submarine.MainSub;
            if (mainSub == null) { return; }
            List<string> parts = null;
            int level = -1;
            foreach (var player in Character.CharacterList)
            {
                if (player.IsBot || player.Removed || player.IsDead || !player.IsHuman || !player.IsOnPlayerTeam) { continue; }
                if (!Escort.IsAway(player))
                {
                    if (said.TryGetValue(player, out var back) && back.Level >= 2)
                    {
                        DebugConsole.NewMessage($"[CWP 船況] {player.Name} 回到船上了", Color.LightGreen);
                    }
                    said.Remove(player);
                    continue;
                }
                if (level < 0)
                {
                    WorldState.Refresh();
                    parts = Status(mainSub, out level);
                }
                said.TryGetValue(player, out var last);
                if (level == 0)
                {
                    if (last == null) { continue; }
                    if (double.IsNaN(last.QuietSince)) { last.QuietSince = now; }
                    if (now - last.QuietSince < QuietFor) { continue; }
                    if (last.Level >= 1)
                    {
                        SpeakTo(player, Talk.Report, $"{player.DisplayName}，船上的狀況穩定下來了。", "cwpawayok", 30f);
                        DebugConsole.NewMessage($"[CWP 船況] → {player.Name}：船上的狀況穩定下來了", Color.LightGreen);
                    }
                    said.Remove(player);
                    continue;
                }
                if (last != null) { last.QuietSince = double.NaN; }
                string text = string.Join("、", parts);
                // Worse = a higher level than the last report (a dip and back within the quiet time doesn't count).
                bool worse = last == null || level > last.Level;
                double repeat = level >= 2 ? RepeatUrgent : RepeatWarn;
                if (!worse && (now - last.Time < repeat || (text == last.Text && level < 2))) { continue; }
                said[player] = new Said { Level = level, Time = now, Text = text };
                var speaker = Speaker(player);
                bool escort = speaker != null && Escort.Of(speaker)?.Charge == player;
                string tail = level >= 2 ? (escort ? "我們快回船！" : "快回船！") : "";
                string line = $"{player.DisplayName}，船上{text}！{tail}";
                if (speaker != null) { Speak(speaker, Talk.Alert, line, "cwpawayalert", 0f); }
                DebugConsole.NewMessage($"[CWP 船況] → {player.Name}（在外面）：{text}{(level >= 2 ? "｜叫回船" : "")}（{speaker?.Name ?? "沒有能通話的船員"}）",
                    level >= 2 ? Color.Orange : Color.LightBlue);
            }
            foreach (var gone in said.Keys.Where(c => c.Removed || c.IsDead).ToList()) { said.Remove(gone); }
        }

        /// <summary>What is wrong aboard; level 2 = come back (boarders, crisis, crew down, no power), 1 = worth knowing.</summary>
        private static List<string> Status(Submarine mainSub, out int level)
        {
            level = 0;
            var parts = new List<string>();
            var intruders = WorldState.Intruders.Where(c => !c.Removed && !c.IsDead).ToList();
            if (intruders.Count > 0)
            {
                level = 2;
                var names = intruders.GroupBy(c => c.DisplayName).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key);
                parts.Add($"有 {intruders.Count} 個敵人登艦（{string.Join("、", names.Take(3))}）");
            }
            else if (WorldState.Boarded)
            {
                // Out of sight for a moment (they hop between rooms): still boarded.
                level = 2;
                parts.Add("有敵人登艦");
            }
            var crew = Character.CharacterList.Where(c => c.IsHuman && c.IsOnPlayerTeam && !c.IsDead && !c.Removed && WorldState.IsInside(c, mainSub)).ToList();
            var down = crew.Where(c => c.IsIncapacitated).ToList();
            if (down.Count > 0)
            {
                level = 2;
                parts.Add($"{string.Join("、", down.Take(3).Select(c => c.Name))} 倒地");
            }
            var dead = Character.CharacterList.Count(c => c.IsHuman && c.IsOnPlayerTeam && c.IsDead && !c.Removed && WorldState.IsInside(c, mainSub));
            if (DamageControl.Level >= 2)
            {
                level = 2;
                parts.Add($"危急（{DamageControl.CrisisReason}）");
            }
            else if (DamageControl.Breaches > 0)
            {
                level = System.Math.Max(level, 1);
                parts.Add($"破洞 {DamageControl.Breaches} 個{(DamageControl.FloodedRooms > 0 ? $"、淹水 {DamageControl.FloodedRooms} 間" : "")}");
            }
            if (FireFighting.Active)
            {
                level = System.Math.Max(level, 1);
                parts.Add("起火");
            }
            if (DamageControl.ReactorUrgent)
            {
                level = 2;
                parts.Add("沒有動力");
            }
            var infected = crew.Where(c => Husks.Strength(c, out _) >= InfectedShown).ToList();
            if (infected.Count > 0)
            {
                level = System.Math.Max(level, infected.Any(c => Husks.Strength(c, out _) >= 50f) ? 2 : 1);
                parts.Add($"{infected.Count} 人感染畫皮寄生蟲");
            }
            if (dead > 0) { parts.Add($"已經有 {dead} 人陣亡"); }
            return parts;
        }

        /// <summary>The escort out with the player, else a conscious crewmate whose radio works.</summary>
        private static Character Speaker(Character player)
        {
            var escort = Escort.TeamOf(player).Select(e => e.character).FirstOrDefault(c => !c.IsIncapacitated);
            if (escort != null) { return escort; }
            return Character.CharacterList
                .Where(c => c.IsBot && c.IsOnPlayerTeam && !c.IsDead && !c.IsIncapacitated && !c.Removed && ChatMessage.CanUseRadio(c, out _))
                .OrderByDescending(c => c.Info?.Job?.Prefab?.Identifier == "captain" ? 1 : 0)
                .FirstOrDefault();
        }

        private static void Speak(Character speaker, Talk kind, string text, string id, float cooldown) =>
            Speech.Say(speaker, kind, Topic.SubAlert, text, id, cooldown);

        private static void SpeakTo(Character player, Talk kind, string text, string id, float cooldown)
        {
            var speaker = Speaker(player);
            if (speaker != null) { Speak(speaker, kind, text, id, cooldown); }
        }
    }
}
