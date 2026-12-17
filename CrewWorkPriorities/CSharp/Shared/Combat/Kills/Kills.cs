using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 擊殺歡呼 (kills). Vanilla's "target down" doesn't say which one, how far off or who got it. Whoever killed
    /// something cheers with its name and the distance (from the turret for a gunner, from themselves otherwise);
    /// several in a row become one line. For a player's kill the nearest crewmate cheers. The vanilla line is left out.
    /// </summary>
    internal static partial class Kills
    {
        internal static Module Register() => new Module("擊殺歡呼")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Kills", Settings.Load) },
            // 2.22.2 M4: no patch on Character.Kill; every character's Character.OnDeath is subscribed (Kills.Deaths), which
            // vanilla's Kill invokes once, after CauseOfDeath is set and before its talents and achievements (ds_all.cs 8691).
        };

        /// <summary>&lt;Kills&gt;: who killed what from how far.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>A crewmate cheers for a player's kill, too.</summary>
            public static bool Players = true;
            /// <summary>Kills this close together become one line (seconds).</summary>
            public static float Merge = 2f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Players = r.Bool("players", true);
                Merge = r.Float("merge", 2f, 0f, 15f);
            }
        }

        private const string VanillaLine = "killedtarget";
        private const double UpdateInterval = 0.25;
        /// <summary>A long run of kills is still reported this often.</summary>
        private const double MaxMerge = 6.0;
        /// <summary>Closer than this it was hand to hand.</summary>
        private const float Close = 2f;
        private const int MaxNames = 4;
        private static readonly string[] Cheers = { "打中了！", "漂亮！", "解決了！", "正中要害！", "幹得好！" };

        private sealed class Streak
        {
            public readonly List<(string Name, float Distance)> Kills = new List<(string, float)>();
            public string With;
            public bool Turret, Boss;
            public double First, Last;
        }

        private static readonly Dictionary<Character, Streak> streaks = new Dictionary<Character, Streak>();
        private static double nextUpdate;
        private static int total;

        public static void Reset()
        {
            ResetDeaths();
            streaks.Clear();
            nextUpdate = 0;
            total = 0;
        }

        /// <summary>Vanilla's line about the same kill.</summary>
        internal static bool Replaces(string id) =>
            Settings.Enabled && Config.Enabled && id.StartsWith(VanillaLine, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// An enemy's death is recorded: not a pet, not crew, not a friendly NPC (until 2.22.2 the Character.Kill prefix
        /// asked this just before the death; none of these changes as it dies). Not <see cref="WorldState.IsHostile"/>: on the
        /// brink of death it's unconscious, and that doesn't count as hostile.
        /// </summary>
        private static bool Counts(Character c) => c != null && !c.IsPet && !Sides.IsCrew(c) && c.TeamID != CharacterTeamType.FriendlyNPC;

        /// <summary>
        /// Character.OnDeath (vanilla invokes it once per death, inside Kill): ShipEvents.CharacterDied for everyone, then an
        /// enemy's kill is recorded as the Kill postfix did.
        /// </summary>
        private static void Died(Character victim, CauseOfDeath cause)
        {
            try
            {
                if (victim == null || !Config.IsAuthority) { return; }
                ShipEvents.Publish(ShipEventKind.CharacterDied, victim.ID, victim.CurrentHull?.ID ?? 0);
                if (!Counts(victim) || !victim.IsDead || !Settings.Enabled || !Config.Enabled) { return; }
                Record(victim);
            }
            catch (Exception e) { ModLog.Error("Kills.Kill", e); }
        }

        private static void Record(Character victim)
        {
            var cause = victim.CauseOfDeath;
            // Bled out: whoever wounded it last. Crushed or drowned: nobody's.
            var killer = cause?.Killer ?? (cause?.Type == CauseOfDeathType.Affliction ? victim.LastAttacker : null);
            if (killer == null || killer.Removed || !killer.IsHuman || !Sides.IsCrew(killer)) { return; }
            var turret = Weapon(cause, killer, out string with);
            Vector2 from = turret?.Item.WorldPosition ?? killer.WorldPosition;
            float distance = Vector2.Distance(from, victim.WorldPosition) * Physics.DisplayToRealWorldRatio;
            total++;
            Log.Line($"[CWP 擊殺] {killer.Name}{(with == null ? "" : $" 用 {with}")} 在 {distance:0} 公尺外打死 {victim.DisplayName}", Color.LightGreen);
            double now = Timing.TotalTime;
            if (!streaks.TryGetValue(killer, out var streak)) { streaks[killer] = streak = new Streak { First = now }; }
            streak.Kills.Add((victim.DisplayName, distance));
            streak.Last = now;
            streak.With = with;
            streak.Turret = turret != null;
            streak.Boss |= Gunnery.IsBoss(victim);
        }

        /// <summary>
        /// What did it: the gun or turret the round came from, else the weapon itself. The last thing that damaged it may
        /// be somebody else's: only named if it's the killer's.
        /// </summary>
        private static Turret Weapon(CauseOfDeath cause, Character killer, out string name)
        {
            name = null;
            if (cause.DamageSource is not Item source) { return null; }
            var weapon = source.GetComponent<Projectile>()?.Launcher ?? source;
            if (weapon.GetComponent<Turret>() is Turret turret)
            {
                if (turret.User != killer && source.GetComponent<Projectile>()?.User != killer) { return null; }
                name = weapon.Name;
                return turret;
            }
            if (weapon.GetRootInventoryOwner() == killer) { name = weapon.Name; }
            return null;
        }

        public static void Update()
        {
            double now = Timing.TotalTime;
            Subscribe(now);
            if (streaks.Count == 0 || now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            foreach (var (killer, streak) in streaks.ToList())
            {
                if (now - streak.Last < Settings.Merge && now - streak.First < MaxMerge) { continue; }
                streaks.Remove(killer);
                Cheer(killer, streak);
            }
        }

        private static void Cheer(Character killer, Streak streak)
        {
            bool own = killer.IsBot;
            // 2.21.0 minds: a bot's own kill (one per streak) lifts its morale.
            if (own) { Minds.Feel(killer, MindEvent.Kill); }
            if (!own && !Settings.Players) { return; }
            var speaker = own ? killer : Witness(killer);
            if (speaker == null || speaker.Removed || speaker.IsDead || speaker.IsIncapacitated) { return; }
            string cheer = streak.Boss ? "太好了！" : Cheers[Rand.Int(Cheers.Length)];
            string who = own ? "" : $"{killer.DisplayName} ";
            float farthest = streak.Kills.Max(k => k.Distance);
            string text;
            if (streak.Kills.Count == 1)
            {
                string name = streak.Kills[0].Name;
                string where = farthest < Close ? "近身" : $"{(streak.Turret ? $"用{streak.With}" : "")}在 {farthest:0} 公尺外";
                text = streak.Boss ? $"{cheer}{who}{where}打倒了 {name}！" : $"{cheer}{who}{where}打死 {name}！";
            }
            else
            {
                var groups = streak.Kills.GroupBy(k => k.Name).OrderByDescending(g => g.Count()).Select(g => g.Count() > 1 ? $"{g.Key} ×{g.Count()}" : g.Key).ToList();
                string names = string.Join("、", groups.Take(MaxNames)) + (groups.Count > MaxNames ? " 等" : "");
                text = $"{cheer}{who}{(streak.Turret ? $"用{streak.With}" : "")}連續打死 {names}{(farthest < Close ? "" : $"，最遠 {farthest:0} 公尺")}！";
            }
            Speech.Say(speaker, Talk.Report, Topic.Kill, text, $"cwpkill{killer.ID}", 1f, fresh: true);
        }

        /// <summary>The crewmate nearest to the player who can say something.</summary>
        private static Character Witness(Character player)
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.IsIncapacitated || !c.CanSpeak) { continue; }
                float d = Vector2.DistanceSquared(c.WorldPosition, player.WorldPosition);
                if (d >= bestDistance) { continue; }
                best = c;
                bestDistance = d;
            }
            return best;
        }

        public static string Summary() => Settings.Enabled ? $"擊殺：{total} 隻" : "擊殺歡呼：關閉";
    }
}
