using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Leaks a bot gave up on: when it tries again, and when it leaves one alone for a while.</summary>
    internal static partial class TaskSpawner
    {
        private const double LeakHold = 180.0;
        private static readonly Dictionary<(Character, Gap), (int Count, double Last)> leakGiveUps = new Dictionary<(Character, Gap), (int, double)>();

        /// <summary>
        /// Leaks a bot gave up on are retried during damage control — except one it gave up on twice (no path to it,
        /// stuck on the way): that one waits <see cref="LeakHold"/> seconds, instead of the bot standing at the same
        /// spot again and again while the crew needs it elsewhere.
        /// </summary>
        private static void RetryLeaks(Character character, HashSet<Gap> ignored)
        {
            double now = Timing.TotalTime;
            if (leakGiveUps.Count > 512) { leakGiveUps.Clear(); }
            foreach (var gap in ignored.ToList())
            {
                var key = (character, gap);
                leakGiveUps.TryGetValue(key, out var g);
                if (g.Count >= 2)
                {
                    if (now - g.Last < LeakHold) { continue; }
                    leakGiveUps.Remove(key);
                    ignored.Remove(gap);
                    continue;
                }
                g.Count = now - g.Last > LeakHold ? 1 : g.Count + 1;
                g.Last = now;
                leakGiveUps[key] = g;
                if (g.Count >= 2)
                {
                    string where = gap.FlowTargetHull?.DisplayName.Value ?? (gap.linkedTo.FirstOrDefault() as Hull)?.DisplayName.Value ?? "艙外";
                    DebugConsole.NewMessage($"[CWP] {character.Name}：{where} 的破洞兩次都到不了 → {LeakHold / 60:0} 分鐘內不再派他去，先做別的", Color.Orange);
                    Speech.Say(character, Talk.Help, Topic.Damage, $"{where}的破洞我過不去，先做別的，誰能過去補一下？", $"cwpleak{gap.ID}", (float)LeakHold, crew: true);
                    continue;
                }
                ignored.Remove(gap);
            }
        }

        /// <summary>A leak the bot gave up on twice is held back a while (vanilla clears its ignore list on every reselect).</summary>
        internal static bool LeakHeld(Character character, Gap gap) =>
            character != null && gap != null && leakGiveUps.TryGetValue((character, gap), out var g) && g.Count >= 2 && Timing.TotalTime - g.Last < LeakHold;

        /// <summary>
        /// Vanilla's leak check (also used when scanning and reporting): a held-back leak isn't a target for that bot, nor
        /// one in the flames' reach (vanilla welds in the fire; FireSafety).
        /// </summary>
        public static void FixLeaksValidPostfix(Gap gap, Character character, ref bool __result)
        {
            if (__result && Config.IsAuthority && (LeakHeld(character, gap) || FireSafety.LeakInFire(gap, character))) { __result = false; }
        }
    }
}
