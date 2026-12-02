using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 補給與撤退: when a team out there has to turn back. Air used to be everyone's own business until the tank was
    /// empty, however far from the sub. Now each one's air left (the worn tank and the spares, at the rate it is really
    /// being used) is compared with the time back along the way they came, the leader's too:
    /// - not much more than that: the leader is told;
    /// - only enough to get back: the leader is asked to turn round, again every now and then;
    /// - a bot that still hasn't started back leaves on its own while it can make it.
    /// Guards say when they are out of ammunition; when all of them are, the team is told to pull out.
    /// </summary>
    internal static class Supplies
    {
        internal static Module Register() => new Module("補給與撤退") { Tick = (m, c) => Update(), Reset = Reset, Sections = new[] { new SettingsSection("Supplies", Settings.Load) } };

        /// <summary>&lt;Supplies&gt;: the point of no return of a team outside.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>The way back takes this much longer than its length says.</summary>
            public static float Margin = 1.5f;
            /// <summary>Seconds of air to have left on arrival.</summary>
            public static float Reserve = 90f;
            /// <summary>Seconds before that point the leader is told the first time.</summary>
            public static float Notice = 90f;
            /// <summary>Bots leave on their own when they have to.</summary>
            public static bool Leave = true;
            public static bool Ammo = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Margin = r.Float("margin", 1.5f, 1f, 3f);
                Reserve = r.Float("reserve", 90f, 0f, 300f);
                Notice = r.Float("notice", 90f, 0f, 600f);
                Leave = r.Bool("leave", true);
                Ammo = r.Bool("ammo", true);
            }
        }

        private const double Interval = 2.0;
        private const float SwimSpeed = 150f;
        /// <summary>Tank percent a second until it has been measured.</summary>
        private const float DefaultRate = 0.4f;
        private const float MinRate = 0.05f;
        private const float MaxRate = 2f;
        private const double CallInterval = 45.0;
        private const double NoticeInterval = 180.0;
        private const float LeaveAfter = 15f;

        private sealed class Gauge
        {
            public Item Tank;
            public float Level;
            public double At;
            public float Rate = DefaultRate;
        }

        private static readonly Dictionary<Character, Gauge> gauges = new Dictionary<Character, Gauge>();
        private static readonly Dictionary<string, double> called = new Dictionary<string, double>();
        /// <summary>Going back for air, with the seconds of air each had when it set off.</summary>
        private static readonly Dictionary<Character, float> leaving = new Dictionary<Character, float>();
        /// <summary>This much more air than when it set off: someone gave it a tank.</summary>
        private const float MoreAir = 60f;
        private static double nextUpdate;
        private static int notices, left;

        public static void Reset()
        {
            gauges.Clear();
            called.Clear();
            leaving.Clear();
            progress.Clear();
            nextUpdate = 0.0;
            notices = left = 0;
        }

        public static string Summary() => !Settings.Enabled ? "補給與撤退：關閉" :
            $"補給與撤退：提醒 {notices} 次、自己先回船 {left} 次" + (leaving.Count > 0 ? $"（{string.Join("、", leaving.Keys.Select(c => c.Name))} 正在回船）" : "");

        /// <summary>Going back for air on its own right now.</summary>
        internal static bool IsLeaving(Character bot) => leaving.ContainsKey(bot);

        /// <summary>Seconds of air left in the gear it wears and the spares it carries; infinite when it needs none.</summary>
        internal static float AirLeft(Character c)
        {
            if (!c.NeedsAir || c.Inventory == null) { return float.PositiveInfinity; }
            if (DivingGear.WornDivingGear(c, out float level) == null) { return c.CurrentHull != null && !c.AnimController.HeadInWater ? float.PositiveInfinity : 0f; }
            float rate = gauges.TryGetValue(c, out var g) ? g.Rate : DefaultRate;
            var worn = new[] { InvSlotType.OuterClothes, InvSlotType.Head, InvSlotType.InnerClothes }.Select(s => c.Inventory.GetItemInLimbSlot(s)).Where(i => i != null).ToList();
            float spare = c.Inventory.FindAllItems(i => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage > 5f && i.GetComponent<Holdable>() != null &&
                    !worn.Any(w => w.OwnInventory?.Contains(i) == true), recursive: true).Sum(i => i.ConditionPercentage);
            return (Math.Max(level, 0f) + spare) / rate;
        }

        /// <summary>Seconds back to our sub along the way it came (the straight line and a half when there is none).</summary>
        internal static float WayHome(Character c) => Trail.LengthHome(c) / SwimSpeed;

        /// <summary>How long it can stay before it has to turn back (negative: too late to be comfortable).</summary>
        internal static float Spare(Character c) => AirLeft(c) - WayHome(c) * Settings.Margin - Settings.Reserve;

        /// <summary>From the per-bot tick; every two seconds for everyone out with escorts.</summary>
        public static void Update()
        {
            double now = Timing.TotalTime;
            if (now < nextUpdate || !Config.IsAuthority) { return; }
            nextUpdate = now + Interval;
            foreach (var c in leaving.Keys.Where(c => c.Removed || c.IsDead || (c.CurrentHull != null && WorldState.IsCrewSub(c.Submarine)) || Escort.Of(c) == null).ToList()) { leaving.Remove(c); }
            if (!Settings.Enabled || !Config.Enabled) { leaving.Clear(); return; }
            foreach (var c in Character.CharacterList.Where(c => !c.Removed && !c.IsDead && c.IsHuman && c.IsOnPlayerTeam)) { Measure(c, now); }
            foreach (var c in gauges.Keys.Where(c => c.Removed || c.IsDead).ToList()) { gauges.Remove(c); }
            if (called.Count > 128) { called.Clear(); }
            foreach (var charge in Escort.Charges())
            {
                if (!Escort.IsAway(charge) || charge.IsIncapacitated) { continue; }
                var team = Escort.TeamOf(charge).Where(e => e.InField).ToList();
                if (team.Count == 0) { continue; }
                Air(charge, team, now);
                if (Settings.Ammo) { Ammo(charge, team, now); }
            }
        }

        private static void Measure(Character c, double now)
        {
            var gear = DivingGear.WornDivingGear(c, out float level);
            var tank = gear?.OwnInventory?.AllItems.FirstOrDefault(i => i.HasTag(Tags.OxygenSource));
            if (tank == null)
            {
                gauges.Remove(c);
                return;
            }
            if (!gauges.TryGetValue(c, out var g) || g.Tank != tank || level > g.Level + 0.5f)
            {
                gauges[c] = new Gauge { Tank = tank, Level = level, At = now, Rate = g?.Rate ?? DefaultRate };
                return;
            }
            double span = now - g.At;
            if (span < 10.0) { return; }
            float used = (g.Level - level) / (float)span;
            // In a room with air vanilla uses none: that says nothing about the way back. Nor does a sudden drop that no
            // breathing explains (a leak, someone taking from it).
            if (used > MinRate && used < MaxRate) { g.Rate = MathHelper.Lerp(g.Rate, used, 0.5f); }
            g.Level = level;
            g.At = now;
        }

        private static bool Say(string key, double now, double interval)
        {
            if (called.TryGetValue(key, out double last) && now - last < interval) { return false; }
            called[key] = now;
            return true;
        }

        private static void Air(Character charge, List<AIObjectiveEscort> team, double now)
        {
            foreach (var bot in team.Select(e => e.character))
            {
                // Given a tank on the way: enough again from where the leader is (not from here: that gets better all the
                // way home, and it would turn round halfway only to set off again).
                if (!leaving.TryGetValue(bot, out float had)) { continue; }
                float air = AirLeft(bot);
                if (air < had + MoreAir || air - WayHome(charge) * Settings.Margin - Settings.Reserve < Settings.Notice) { continue; }
                leaving.Remove(bot);
                Escort.Log(bot, $"換到氧氣瓶了（還能撐 {air:0} 秒）→ 不用先回船，繼續跟著 {charge.Name}", Color.LightGreen);
            }
            Character first = null;
            float least = float.PositiveInfinity;
            foreach (var c in team.Select(e => e.character).Append(charge))
            {
                float spare = Spare(c);
                if (spare < least)
                {
                    least = spare;
                    first = c;
                }
            }
            if (first == null || least > Settings.Notice) { return; }
            var speaker = first.IsBot ? first : team.OrderBy(e => Vector2.DistanceSquared(e.character.WorldPosition, charge.WorldPosition)).First().character;
            string whose = first == charge ? "你的氧氣" : "我的氧氣";
            string detail = $"氧氣還能撐 {AirLeft(first):0} 秒，回船約 {WayHome(first):0} 秒（{Trail.LengthHome(first) / 100f:0} 公尺）";
            if (least > 0f)
            {
                if (!Say($"air{charge.ID}", now, NoticeInterval)) { return; }
                notices++;
                Escort.Log(speaker, $"{first.Name} {detail} → 最多再待 {least:0} 秒", Color.Orange);
                Speech.Say(speaker, Talk.Report, Topic.Escort, $"{charge.DisplayName}，{whose}最多再待 {Math.Max(least, 10f):0} 秒，就要回頭了。", $"cwpsupplies{charge.ID}", 60f);
                return;
            }
            if (Say($"back{charge.ID}", now, CallInterval))
            {
                notices++;
                Escort.Log(speaker, $"{first.Name} {detail} → 該回頭了", Color.Orange);
                Speech.Say(speaker, Talk.Alert, Topic.Escort, $"{charge.DisplayName}，{whose}只夠回船了，現在就回頭吧！", $"cwpsuppliesback{charge.ID}", 40f, crew: true, fresh: true);
            }
            if (!Settings.Leave) { return; }
            foreach (var escort in team)
            {
                var bot = escort.character;
                // Told a moment ago and still not on the way: on its own, with nearly all of the reserve (two of three
                // died a few metres from the sub when only half of it was left for whatever goes wrong on the way).
                if (leaving.ContainsKey(bot) || escort.IsDragging || Spare(bot) > -LeaveAfter || HeadingHome(charge)) { continue; }
                leaving[bot] = AirLeft(bot);
                left++;
                Escort.Log(bot, $"氧氣還能撐 {AirLeft(bot):0} 秒，回船約 {WayHome(bot):0} 秒 → 自己先回船換氧氣，換好再出來", Color.Orange);
                Speech.Say(bot, Talk.Alert, Topic.Escort, $"{charge.DisplayName}，我的氧氣再不走就回不去了，我先回船換瓶再來！", $"cwpsuppliesleave{bot.ID}", 60f, fresh: true);
            }
        }

        private static readonly Dictionary<Character, (float Distance, double At)> progress = new Dictionary<Character, (float, double)>();

        /// <summary>The leader has got nearer to the sub over the last few seconds.</summary>
        private static bool HeadingHome(Character charge)
        {
            double now = Timing.TotalTime;
            float distance = Trail.LengthHome(charge);
            if (progress.Count > 32) { progress.Clear(); }
            if (!progress.TryGetValue(charge, out var before) || now - before.At > 20.0)
            {
                progress[charge] = (distance, now);
                return false;
            }
            return distance < before.Distance - 300f;
        }

        private static void Ammo(Character charge, List<AIObjectiveEscort> team, double now)
        {
            var guards = team.Where(e => e.Role == EscortRole.Guard && e.HasGun).ToList();
            if (guards.Count == 0) { return; }
            var dry = guards.Where(e => !e.HasRounds).ToList();
            if (dry.Count == guards.Count)
            {
                if (!Say($"dry{charge.ID}", now, 90.0)) { return; }
                notices++;
                Escort.Log(dry[0].character, "護衛都沒有彈藥了 → 該撤了", Color.Orange);
                Speech.Say(dry[0].character, Talk.Alert, Topic.Escort, $"{charge.DisplayName}，我們都沒子彈了，該撤了！", $"cwpammo{charge.ID}", 60f, crew: true);
                return;
            }
            foreach (var e in dry)
            {
                if (!Say($"dry{e.character.ID}", now, 180.0)) { continue; }
                notices++;
                Escort.Log(e.character, "沒有彈藥了", Color.Orange);
                Speech.Say(e.character, Talk.Help, Topic.Escort, $"{charge.DisplayName}，我沒子彈了！", $"cwpammo{e.character.ID}", 60f);
            }
        }
    }
}
