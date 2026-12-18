using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Leaks a bot gave up on: when it tries again, and when it leaves one alone for a while. 2.22.4 (K4, roadmap "FailMemory
    /// wider"): the hold after the second give-up is the failure memory's (per bot and gap, <see cref="Cooldowns.Unreachable"/>),
    /// so the damage board's seal cells and this filter read one table; the give-ups are still counted here. 2.22.4 review
    /// (paths-5, spec-14): behind &lt;DamageFixes leakmemory&gt; (off: the 2.22.3 table here, <see cref="Held"/>), and asked
    /// without building words (FailMemory.IsHeld: vanilla's per-gap target test runs it).
    /// </summary>
    internal static partial class TaskSpawner
    {
        /// <summary>How long a leak given up on twice stays held for that bot (the failure memory's unreachable cool-down).</summary>
        private const double LeakHold = Cooldowns.Unreachable;
        /// <summary>The words the failure memory keeps with a held leak.</summary>
        private const string LeakHeldWhy = "兩次都到不了";
        private static readonly Dictionary<(Character, Gap), (int Count, double Last)> leakGiveUps = new Dictionary<(Character, Gap), (int, double)>();
        /// <summary>Give-ups WeldWatch has counted already: the retry that finds them on the ignore list doesn't count them again.</summary>
        private static readonly HashSet<(Character, Gap)> leakCounted = new HashSet<(Character, Gap)>();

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
                // Judged out of the welders' reach: nobody's to retry (and not this bot's give-up) while that holds.
                if (WeldReach.Holds(gap)) { continue; }
                var key = (character, gap);
                leakGiveUps.TryGetValue(key, out var g);
                if (g.Count >= 2)
                {
                    leakCounted.Remove(key);
                    if (HeldFor(character, gap)) { continue; }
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
                    Hold(character, gap, now);
                    string where = gap.FlowTargetHull?.DisplayName.Value ?? (gap.linkedTo.FirstOrDefault() as Hull)?.DisplayName.Value ?? "艙外";
                    Log.Line($"[CWP] {character.Name}：{where} 的破洞兩次都到不了 → {LeakHold / 60:0} 分鐘內不再派他去，先做別的", Color.Orange);
                    Speech.Say(character, Talk.Help, Topic.Damage, $"{where}的破洞我過不去，先做別的，誰能過去補一下？", $"cwpleak{gap.ID}", (float)LeakHold, crew: true);
                    continue;
                }
                ignored.Remove(gap);
            }
        }

        /// <summary>
        /// A leak the bot gave up on twice is held back a while (vanilla clears its ignore list on every reselect), and one
        /// judged out of the welders' reach for the whole crew until something changes (<see cref="WeldReach.Holds"/>).
        /// For who is given what to seal (the dispatch, the seal guard).
        /// </summary>
        internal static bool LeakHeld(Character character, Gap gap) => HeldFor(character, gap) || WeldReach.Holds(gap);

        /// <summary>
        /// This bot gave up on the leak twice, the last time less than <see cref="LeakHold"/> s ago: with &lt;DamageFixes
        /// leakmemory&gt; the failure memory holds the gap's seal duty for it (any slot; a later end of that duty without a
        /// cool-down, such as done, forgets it); off, this file's own count (2.22.3, <see cref="Held"/>).
        /// </summary>
        private static bool HeldFor(Character character, Gap gap)
        {
            if (character == null || gap == null) { return false; }
            if (Fixes.LeakMemory.On) { return FailMemory.IsHeld(character, Dispatch.SealKey(gap), Timing.TotalTime); }
            return leakGiveUps.TryGetValue((character, gap), out var g) && Held(g.Count, Timing.TotalTime - g.Last);
        }

        /// <summary>The second give-up: with &lt;DamageFixes leakmemory&gt; the failure memory keeps the bot off this gap for <see cref="LeakHold"/> s.</summary>
        private static void Hold(Character character, Gap gap, double now)
        {
            if (Fixes.LeakMemory.On) { FailMemory.Note(character, Dispatch.SealKey(gap), EndCause.Unreachable, now, LeakHeldWhy); }
        }

        /// <summary>Given up on twice, the last time less than <see cref="LeakHold"/> s ago. Checked by cwp:selftest.</summary>
        internal static bool Held(int count, double ago) => count >= 2 && ago < LeakHold;

        /// <summary>The count after one more give-up (a new start once the last one is <see cref="LeakHold"/> s old). Checked by cwp:selftest.</summary>
        internal static int Counted(int count, double ago) => ago > LeakHold ? 1 : count + 1;

        /// <summary>
        /// WeldWatch put this bot's weld on the gap down (no progress within twice the reach, the weld blocked): counted
        /// here, since the retries above only run during damage control and its tail. Live run 135 (breachorder high: one
        /// hole, damage control never on): nothing counted, vanilla forgot its ignore list on the next reselect, and the
        /// same bot stood under the hole 15 s again every 40 s. A gap out of the welders' reach doesn't come here: the
        /// weld reach judges that for the whole crew (2.20.1). True: held now (the bot's second give-up).
        /// </summary>
        internal static bool LeakGivenUp(Character character, Gap gap)
        {
            double now = Timing.TotalTime;
            var key = (character, gap);
            leakGiveUps.TryGetValue(key, out var g);
            leakGiveUps[key] = g = (Counted(g.Count, now - g.Last), now);
            leakCounted.Add(key);
            if (g.Count >= 2) { Hold(character, gap, now); }
            return g.Count >= 2;
        }

        private static void ResetLeaks()
        {
            leakGiveUps.Clear();
            leakCounted.Clear();
        }

        /// <summary>
        /// Vanilla's leak check (also used when scanning and reporting): a held-back leak isn't a target for that bot, nor
        /// one in the flames' reach (vanilla welds in the fire; FireSafety), nor a breach in a room the seal guard keeps
        /// it out of this second (a hostile there, the room's welders are complete, ballast that waits: <see cref="SealGuard"/>),
        /// nor one judged out of the welders' reach or with a known hazard at its spot (<see cref="WeldReach.Denies"/>), nor
        /// one in our station the station gate doesn't give it now (2.20.6, <see cref="Dispatch.MaySealAt"/>).
        /// </summary>
        public static void FixLeaksValidPostfix(Gap gap, Character character, ref bool __result)
        {
            if (__result && Config.IsAuthority && LeakDenied(character, gap) != null) { __result = false; }
        }

        /// <summary>
        /// 2.22.2 (K4, SPEC M5): the leak filter above as one call, for the actuated leak duty's abort and the damage board's
        /// cell (the same statics, never copied): true when the bot may seal <paramref name="gap"/> now.
        /// </summary>
        internal static bool LeakAllowed(Character character, Gap gap) => LeakDenied(character, gap) == null;

        /// <summary>Why the leak filter keeps the bot off the gap now (null: it may seal it), in the filter's order.</summary>
        internal static string LeakDenied(Character character, Gap gap)
        {
            if (gap == null || character == null) { return "沒有破洞"; }
            if (HeldFor(character, gap)) { return "兩次都到不了，先放著"; }
            if (FireSafety.LeakInFire(gap, character)) { return "破洞在火裡"; }
            if (SealGuard.Denies(character, gap)) { return "封焊分配沒給這間"; }
            if (WeldReach.Denies(character, gap)) { return "焊不到或有危險"; }
            if (!Dispatch.MaySealAt(character, gap)) { return "哨站不給焊"; }
            if (Roster.TetherBlocks(character, gap.FlowTargetHull ?? gap.linkedTo.OfType<Hull>().FirstOrDefault())) { return "離崗位太遠"; }
            return null;
        }
    }
}
