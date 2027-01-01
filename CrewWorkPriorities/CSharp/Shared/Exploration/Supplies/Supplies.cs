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
    internal static partial class Supplies
    {
        internal static Module Register() => new Module("補給與撤退") { Tick = (m, c) => Update(), Sections = new[] { new SettingsSection("Supplies", Settings.Load) } };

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

        private static Dictionary<Character, Gauge> gauges => Mine.gauges;
        private static Dictionary<string, double> called => Mine.called;
        /// <summary>Going back for air, with the seconds of air each had when it set off.</summary>
        private static Dictionary<Character, float> leaving => Mine.leaving;
        /// <summary>This much more air than when it set off: someone gave it a tank.</summary>
        private const float MoreAir = 60f;
        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref int notices => ref Mine.notices;
        private static ref int left => ref Mine.left;

        public static string Summary() => !Settings.Enabled ? "補給與撤退：關閉" :
            $"補給與撤退：提醒 {notices} 次、自己先回船 {left} 次" + (leaving.Count > 0 ? $"（{string.Join("、", leaving.Keys.Select(c => c.Name))} 正在回船）" : "");

        /// <summary>Going back for air on its own right now.</summary>
        internal static bool IsLeaving(Character bot) => leaving.ContainsKey(bot);

        /// <summary>Seconds of air left in the gear it wears and the spares it carries; infinite when it needs none.</summary>
        internal static float AirLeft(Character c, Item giving = null)
        {
            if (!c.NeedsAir || c.Inventory == null) { return float.PositiveInfinity; }
            if (DivingGear.WornDivingGear(c, out float level) == null) { return c.CurrentHull != null && !c.AnimController.HeadInWater ? float.PositiveInfinity : 0f; }
            float rate = gauges.TryGetValue(c, out var g) ? g.Rate : DefaultRate;
            // An escort can only swap its usable spares. A player can use a partially filled spare manually.
            float spare = 0f;
            float minimum = c.IsBot ? AIObjectiveEscort.SpareTankMin : 5f;
            foreach (var item in c.Inventory.FindAllItems(i => i != giving && Escort.UsableSpare(i, minimum), recursive: true))
            {
                if (!c.IsBot && (item.ConditionPercentage <= 5f || item.GetComponent<Holdable>() == null)) { continue; }
                spare += item.ConditionPercentage;
            }
            return (Math.Max(level, 0f) + spare) / rate;
        }

        /// <summary>Seconds back to our sub along the way it came (the straight line and a half when there is none).</summary>
        internal static float WayHome(Character c) => Trail.LengthHome(c) / SwimSpeed;

        /// <summary>How long it can stay before it has to turn back (negative: too late to be comfortable).</summary>
        internal static float Spare(float air, float wayHome) => air - wayHome * Settings.Margin - Settings.Reserve;

        /// <summary>Charge the detour both ways. The recipient's old cylinder cannot be promised as a spare.</summary>
        internal static bool CanDonate(Character bot, Item tank, float distance)
        {
            if (!Settings.Enabled || !bot.NeedsAir) { return true; }
            return EnoughAfterDelivery(AirLeft(bot, tank), WayHome(bot), distance);
        }

        internal static bool EnoughAfterDelivery(float retainedAir, float homeSeconds, float distance) =>
            Spare(retainedAir, homeSeconds + 2f * distance / SwimSpeed) >= 0f;

        /// <summary>From the per-bot tick; every two seconds for everyone out with escorts.</summary>
        public static void Update()
        {
            double now = GameClock.Now;
            if (now < nextUpdate || !Config.IsAuthority) { return; }
            nextUpdate = now + Interval;
            foreach (var c in leaving.Keys.Where(c => c.Removed || c.IsDead || (c.CurrentHull != null && HomeScope.IsHome(c.Submarine)) || Escort.Of(c) == null).ToList()) { leaving.Remove(c); }
            if (!Settings.Enabled || !Config.Enabled) { leaving.Clear(); progress.Clear(); return; }
            foreach (var c in Character.CharacterList.Where(c => !c.Removed && !c.IsDead && c.IsHuman && Sides.IsCrew(c))) { Measure(c, now); }
            foreach (var c in gauges.Keys.Where(c => c.Removed || c.IsDead).ToList()) { gauges.Remove(c); }
            if (called.Count > 128) { called.Clear(); }
            foreach (var charge in Escort.Charges())
            {
                if (!Sides.IsCrew(charge) || !Escort.IsAway(charge) || charge.IsIncapacitated) { continue; }
                var team = FieldTeam(charge);
                if (team.Count == 0) { continue; }
                Air(charge, team, now);
                if (Settings.Ammo) { Ammo(charge, team, now); }
            }
            // Do not carry a previous outing's inward swim over a return, a dismissal or a change of leader.
            if (progress.Count > 0)
            {
                foreach (var old in progress.Where(p => p.Value.LastAt < now).Select(p => p.Key).ToList()) { progress.Remove(old); }
            }
        }

        /// <summary>Follow starts when the leader leaves. A guard still looking for a suit aboard cannot supply rounds outside.</summary>
        internal static List<AIObjectiveEscort> FieldTeam(Character charge)
        {
            var team = Escort.TeamOf(charge);
            team.RemoveAll(e => !e.OutsideWithTeam);
            return team;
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
            // Observe the whole excursion, including the part before the first air warning. A leader may already be
            // returning by the time a guard has to choose between staying together and leaving alone.
            float distance = Trail.LengthHome(charge);
            float leaderHome = distance / SwimSpeed;
            ReturnTrack track = null;
            if (Settings.Leave)
            {
                if (!progress.TryGetValue(charge, out track)) { progress[charge] = track = new ReturnTrack(); }
                track.Observe(distance, now);
            }
            foreach (var bot in team.Select(e => e.character))
            {
                // Given a tank on the way: enough again from where the leader is (not from here: that gets better all the
                // way home, and it would turn round halfway only to set off again).
                if (!leaving.TryGetValue(bot, out float had)) { continue; }
                float air = AirLeft(bot);
                if (air < had + MoreAir || Spare(air, leaderHome) < Settings.Notice) { continue; }
                leaving.Remove(bot);
                Escort.Log(bot, $"換到氧氣瓶了（還能撐 {air:0} 秒）→ 不用先回船，繼續跟著 {charge.Name}", Color.LightGreen);
            }
            Character first = null;
            float least = float.PositiveInfinity;
            // A winding cave can cut visual contact long before a radio goes silent. A diver knows their own air.
            var observer = team.Find(e => e.SeesLeaderAir(charge));
            foreach (var c in team.Select(e => e.character).Append(charge))
            {
                if (c == charge && observer == null) { continue; }
                float spare = WarningSlack(Spare(AirLeft(c), c == charge ? leaderHome : WayHome(c)), c.IsLowInOxygen);
                if (spare < least)
                {
                    least = spare;
                    first = c;
                }
            }
            if (track != null) { AskToReturn(charge, team, track, first, least, now); }
            if (first == null || least > Settings.Notice) { return; }
            var speaker = first == charge ? observer.character : first;
            string whose = first == charge ? "你的氧氣" : "我的氧氣";
            string detail = $"氧氣還能撐 {AirLeft(first):0} 秒，回船約 {WayHome(first):0} 秒（{Trail.LengthHome(first) / 100f:0} 公尺）";
            if (least > 0f)
            {
                if (!Say($"air{charge.ID}", now, NoticeInterval)) { return; }
                notices++;
                Escort.Log(speaker, $"{first.Name} {detail} → 最多再待 {least:0} 秒", Color.Orange);
                Speech.Say(speaker, Talk.Report, Topic.Escort, $"{charge.DisplayName}，{whose}最多再待 {Math.Floor(least):0} 秒，就要回頭了。", $"cwpsupplies{charge.ID}", 60f);
                return;
            }
            if (Say($"back{charge.ID}", now, CallInterval))
            {
                notices++;
                Escort.Log(speaker, $"{first.Name} {detail} → 該回頭了", Color.Orange);
                Speech.Say(speaker, Talk.Alert, Topic.Escort, $"{charge.DisplayName}，{whose}只夠回船了，現在就回頭吧！", $"cwpsuppliesback{charge.ID}", 40f, crew: true, fresh: true);
            }
            if (track == null) { return; }
            foreach (var escort in team)
            {
                var bot = escort.character;
                // Told a moment ago and still not on the way: on its own, with nearly all of the reserve (two of three
                // died a few metres from the sub when only half of it was left for whatever goes wrong on the way).
                if (leaving.ContainsKey(bot) || escort.IsDragging || escort.TeamRecalled) { continue; }
                float air = AirLeft(bot), home = WayHome(bot);
                if (!MustTurn(Spare(air, home), air, home, bot.IsLowInOxygen) || track.CanFollow(air, home, bot.IsLowInOxygen)) { continue; }
                leaving[bot] = air;
                left++;
                Escort.Log(bot, $"氧氣還能撐 {air:0} 秒，回船約 {home:0} 秒 → 自己先回船換氧氣，換好再出來", Color.Orange);
                Speech.Say(bot, Talk.Alert, Topic.Escort, $"{charge.DisplayName}，我的氧氣再不走就回不去了，我先回船換瓶再來！", $"cwpsuppliesleave{bot.ID}", 60f, fresh: true);
            }
        }

        private static Dictionary<Character, ReturnTrack> progress => Mine.progress;

        /// <summary>One leader's short rolling history. A stop ages out without a periodic false stop during a long swim.</summary>
        internal sealed class ReturnTrack
        {
            private const double Window = 8.0;
            private const float Progress = 300f;
            private readonly Queue<(float Distance, double At)> samples = new Queue<(float, double)>();
            private bool closer;
            internal bool Returning => closer;
            internal bool Asked, Recalled;
            internal Character Limiting;
            internal double LastAt { get; private set; }

            // Even a group heading home cannot wait for a lagging escort already short of the air for its own route.
            internal bool CanFollow(float air, float home, bool lowInOxygen) => closer && air > home && !lowInOxygen;

            internal void Observe(float distance, double now)
            {
                LastAt = now;
                while (samples.Count > 0 && now - samples.Peek().At > Window) { samples.Dequeue(); }
                closer = false;
                foreach (var sample in samples)
                {
                    if (distance < sample.Distance - Progress) { closer = true; break; }
                }
                samples.Enqueue((distance, now));
            }
        }

        private static void Ammo(Character charge, List<AIObjectiveEscort> team, double now)
        {
            var guards = team.Where(e => e.Role == EscortRole.Guard && e.HasGun).ToList();
            if (guards.Count == 0) { return; }
            var dry = guards.Where(e => !e.HasRounds && !e.UnknownAmmo).ToList();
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
