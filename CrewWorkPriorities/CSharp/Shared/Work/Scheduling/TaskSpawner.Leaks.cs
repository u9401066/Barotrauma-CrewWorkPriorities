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
        /// <summary>Give-ups WeldWatch has counted already: the retry that finds them on the ignore list doesn't count them again.</summary>
        private static readonly HashSet<(Character, Gap)> leakCounted = new HashSet<(Character, Gap)>();
        /// <summary>Breaches found out of a welder's reach (WeldWatch), by anyone: how often and when last.</summary>
        private static readonly Dictionary<Gap, (int Count, double Last)> leakOutOfReach = new Dictionary<Gap, (int, double)>();

        /// <summary>
        /// Leaks a bot gave up on are retried during damage control — except one it gave up on twice (no path to it,
        /// stuck on the way): that one waits <see cref="LeakHold"/> seconds, instead of the bot standing at the same
        /// spot again and again while the crew needs it elsewhere.
        /// </summary>
        private static void RetryLeaks(Character character, HashSet<Gap> ignored)
        {
            double now = Timing.TotalTime;
            if (leakGiveUps.Count > 512)
            {
                leakGiveUps.Clear();
                leakCounted.Clear();
            }
            foreach (var gap in ignored.ToList())
            {
                var key = (character, gap);
                leakGiveUps.TryGetValue(key, out var g);
                if (g.Count >= 2)
                {
                    leakCounted.Remove(key);
                    if (now - g.Last < LeakHold) { continue; }
                    leakGiveUps.Remove(key);
                    ignored.Remove(gap);
                    continue;
                }
                // One WeldWatch put down is counted there (and held there after two): only tried again here.
                if (leakCounted.Remove(key))
                {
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

        /// <summary>
        /// A leak the bot gave up on twice is held back a while (vanilla clears its ignore list on every reselect), and one
        /// found out of a welder's reach twice, by anyone, for the whole crew (<see cref="LeakGivenUp"/>).
        /// </summary>
        internal static bool LeakHeld(Character character, Gap gap) =>
            character != null && gap != null && (Held(leakGiveUps.TryGetValue((character, gap), out var g) ? g.Count : 0, Timing.TotalTime - g.Last) ||
                Held(leakOutOfReach.TryGetValue(gap, out var o) ? o.Count : 0, Timing.TotalTime - o.Last));

        /// <summary>Given up on twice, the last time less than <see cref="LeakHold"/> s ago. Checked by cwp:selftest.</summary>
        internal static bool Held(int count, double ago) => count >= 2 && ago < LeakHold;

        /// <summary>The count after one more give-up (a new start once the last one is <see cref="LeakHold"/> s old). Checked by cwp:selftest.</summary>
        internal static int Counted(int count, double ago) => ago > LeakHold ? 1 : count + 1;

        /// <summary>
        /// WeldWatch put this bot's weld on the gap down (no progress within twice the reach): counted here, since the
        /// retries above only run during damage control and its tail. Live run 135 (breachorder high: one hole, damage
        /// control never on): nothing counted, vanilla forgot its ignore list on the next reselect, and the same bot stood
        /// under the hole 15 s again every 40 s. <paramref name="outOfReach"/>: the gap is farther than the welder reaches
        /// from where its path ends; the next bot's reach is the same, so two such findings hold it for everyone
        /// (the room's height, not the bot). True: held now (the bot's second give-up, or the crew's second out of reach).
        /// </summary>
        internal static bool LeakGivenUp(Character character, Gap gap, bool outOfReach, out bool forAll)
        {
            double now = Timing.TotalTime;
            var key = (character, gap);
            leakGiveUps.TryGetValue(key, out var g);
            leakGiveUps[key] = g = (Counted(g.Count, now - g.Last), now);
            leakCounted.Add(key);
            forAll = false;
            if (outOfReach)
            {
                if (leakOutOfReach.Count > 256) { leakOutOfReach.Clear(); }
                leakOutOfReach.TryGetValue(gap, out var o);
                leakOutOfReach[gap] = o = (Counted(o.Count, now - o.Last), now);
                forAll = o.Count >= 2;
            }
            return forAll || g.Count >= 2;
        }

        private static void ResetLeaks()
        {
            leakGiveUps.Clear();
            leakCounted.Clear();
            leakOutOfReach.Clear();
        }

        /// <summary>
        /// Vanilla's leak check (also used when scanning and reporting): a held-back leak isn't a target for that bot, nor
        /// one in the flames' reach (vanilla welds in the fire; FireSafety), nor a breach in a room the seal guard keeps
        /// it out of this second (a hostile there, the room's welders are complete, ballast that waits: <see cref="SealGuard"/>).
        /// </summary>
        public static void FixLeaksValidPostfix(Gap gap, Character character, ref bool __result)
        {
            if (__result && Config.IsAuthority && (LeakHeld(character, gap) || FireSafety.LeakInFire(gap, character) || SealGuard.Denies(character, gap))) { __result = false; }
        }
    }
}
