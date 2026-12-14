using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Several bots firing at one hostile inside the sub (2.20.0; in play five bots drew guns in a ballast tank at once and
    /// one crewman took the gunshot he died of): only a few fire at a time (<see cref="Settings.RoomShooters"/>, those with
    /// a clear line first come; whoever the hostile has hold of or goes for always may), the others hold their fire; in a
    /// room with a crowd (<see cref="Settings.CrowdAt"/>) the accepted chance of hitting a crewmate is much smaller, rounds
    /// through a crewmate aren't accepted and moving crewmates get a wider berth; a bot that just hit a crewmate
    /// (<see cref="InjuryLog"/>) stops firing for a moment; and a repair tool isn't a weapon while crewmates share the room
    /// (vanilla then lets an unarmed bot back away instead of spraying the room).
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>A shooter's slot lasts this long after its last shot (slow weapons reload about this long).</summary>
        private const double ShooterHold = 2.5;
        /// <summary>After hitting a crewmate in a crowd: no shot for this long (unless the hostile is on this bot).</summary>
        private const double FriendlyPause = 5.0;
        private const double CrowdCacheTime = 0.25;
        private static readonly Dictionary<Character, Dictionary<Character, double>> shooters = new Dictionary<Character, Dictionary<Character, double>>();
        private static readonly Dictionary<Character, (double At, Hull A, Hull B, int Count)> crowdCache = new Dictionary<Character, (double, Hull, Hull, int)>();
        private static readonly Dictionary<Character, double> shooterLog = new Dictionary<Character, double>();

        private static void ResetShooters()
        {
            shooters.Clear();
            crowdCache.Clear();
            shooterLog.Clear();
        }

        /// <summary>
        /// A managed bot may fire at a hostile inside the sub: it holds a shooter's slot already (<paramref name="mine"/>),
        /// the hostile has hold of it or goes for it (<paramref name="selfDefence"/>), or fewer than
        /// <paramref name="limit"/> others hold one (0: no limit). Checked by cwp:selftest.
        /// </summary>
        internal static bool ShooterMay(int others, bool mine, bool selfDefence, int limit) => limit <= 0 || mine || selfDefence || others < limit;

        /// <summary>A crowd: this many of the crew (the shooter too) in the shooter's and the hostile's rooms (0: never). Checked by cwp:selftest.</summary>
        internal static bool IsCrowd(int crew, int crowdAt) => crowdAt > 0 && crew >= crowdAt;

        /// <summary>The accepted chance of a wasted round on a crewmate per second of firing: the crowd's (never more than the usual one) in a crowd. Checked by cwp:selftest.</summary>
        internal static float AcceptedRisk(bool crowd, float risk, float crowdRisk) => crowd ? System.Math.Min(risk, crowdRisk) : risk;

        /// <summary>Living crew (humans friendly to the bot, the bot too) in the bot's room and the hostile's; both have to be inside.</summary>
        private static int CrewAround(Character bot, Character enemy)
        {
            Hull a = bot.CurrentHull, b = enemy.CurrentHull;
            if (a == null || b == null) { return 0; }
            double now = Timing.TotalTime;
            if (crowdCache.TryGetValue(bot, out var known) && now - known.At < CrowdCacheTime && known.A == a && known.B == b) { return known.Count; }
            int count = 1;
            foreach (var c in Character.CharacterList)
            {
                if (c == bot || c == enemy || c.Removed || c.IsDead || !c.IsHuman || (c.CurrentHull != a && c.CurrentHull != b)) { continue; }
                if (HumanAIController.IsFriendly(bot, c)) { count++; }
            }
            if (crowdCache.Count > 64) { crowdCache.Clear(); }
            crowdCache[bot] = (now, a, b, count);
            return count;
        }

        /// <summary>The fight is in a crowded room: the stricter line-of-fire rules apply.</summary>
        private static bool Crowded(Character bot, Character enemy) => Settings.CrowdAt > 0 && IsCrowd(CrewAround(bot, enemy), Settings.CrowdAt);

        /// <summary>The hostile has hold of this bot, goes for it, or is on top of it: shooting back is never held.</summary>
        private static bool OnMe(Character bot, Character enemy) =>
            EnemyAIController.IsLatchedTo(enemy, bot) || enemy.AIController?.SelectedAiTarget?.Entity == bot ||
            Vector2.DistanceSquared(bot.WorldPosition, enemy.WorldPosition) < 120f * 120f;

        /// <summary>
        /// Why this bot holds a clear shot at a hostile inside the sub (null: it fires, and holds a shooter's slot for
        /// <see cref="ShooterHold"/> seconds): enough others are firing at it, or it just hit a crewmate in a crowd.
        /// </summary>
        private static string ShooterHeld(Character bot, Character enemy, double now)
        {
            if (bot.CurrentHull == null || enemy.CurrentHull == null) { return null; }
            bool self = OnMe(bot, enemy);
            if (!self && Crowded(bot, enemy) && InjuryLog.FriendlyHitsBy(bot, FriendlyPause) > 0) { return $"剛誤傷過隊友，先停火 {FriendlyPause:0} 秒"; }
            if (Settings.RoomShooters <= 0) { return null; }
            int others = 0;
            bool mine = false;
            if (shooters.TryGetValue(enemy, out var holders))
            {
                foreach (var kv in holders.ToList())
                {
                    var holder = kv.Key;
                    if (holder.Removed || holder.IsDead || holder.IsIncapacitated || now - kv.Value > ShooterHold)
                    {
                        holders.Remove(holder);
                        continue;
                    }
                    if (holder == bot) { mine = true; }
                    else { others++; }
                }
            }
            if (!ShooterMay(others, mine, self, Settings.RoomShooters)) { return $"已經有 {others} 人在打（同一隻在船內最多 {Settings.RoomShooters} 個射手）"; }
            if (holders == null)
            {
                foreach (var gone in shooters.Keys.Where(k => k.Removed || k.IsDead).ToList()) { shooters.Remove(gone); }
                shooters[enemy] = holders = new Dictionary<Character, double>();
            }
            holders[bot] = now;
            return null;
        }

        /// <summary>
        /// A shooter's slot on <paramref name="enemy"/> is free for <paramref name="bot"/> (it holds one, or fewer than
        /// <see cref="Settings.RoomShooters"/> others do); read only (RETARGET's choice), the table isn't changed.
        /// </summary>
        internal static bool ShooterSlotFree(Character enemy, Character bot, double now)
        {
            if (Settings.RoomShooters <= 0 || !shooters.TryGetValue(enemy, out var holders)) { return true; }
            int others = 0;
            foreach (var kv in holders)
            {
                if (kv.Key == bot && now - kv.Value <= ShooterHold) { return true; }
                if (kv.Key != bot && !kv.Key.Removed && !kv.Key.IsDead && now - kv.Value <= ShooterHold) { others++; }
            }
            return others < Settings.RoomShooters;
        }

        /// <summary>The console line for a shot held by the shooters' rule (every <see cref="LogRepeat"/> seconds per bot).</summary>
        private static void HoldShooter(Character bot, Character enemy, string why, double now)
        {
            if (shooterLog.TryGetValue(bot, out double last) && now - last < LogRepeat) { return; }
            if (shooterLog.Count > 64) { shooterLog.Clear(); }
            shooterLog[bot] = now;
            DebugConsole.NewMessage($"[CWP 友傷] {bot.Name} 暫停開火（{enemy.DisplayName}）：{why}", Color.Yellow);
        }

        /// <summary>
        /// A repair tool (welder, cutter) isn't used as a weapon while a crewmate shares the room, unless the hostile has
        /// hold of the bot: with nothing else to fight with vanilla backs the bot away (an unarmed repairer leaves the fight
        /// to those with weapons).
        /// </summary>
        private static bool ToolDown(Character bot, Character enemy, ItemComponent weapon) =>
            Settings.ToolsDown && weapon is RepairTool && !EnemyAIController.IsLatchedTo(enemy, bot) && CrewAround(bot, enemy) >= 2;
    }
}
