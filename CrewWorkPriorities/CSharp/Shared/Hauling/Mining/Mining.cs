using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 採礦 (order "cwpmine"): a bot goes out on its own to mine, without anyone to escort. "Near me" covers the minerals
    /// around where the order was given, "Around the sub" those close to the hull. It's a haul (<see cref="AIObjectiveHaul"/>)
    /// whose list refills itself: aboard it makes room, takes a cutter with a full tank, a fresh tank for its suit, a
    /// spare and a bag; outside it cuts and picks up until it's full, brings the ore home, puts it away, tops up and
    /// goes again, until nothing is left. A hostile close by that no turret covers, or running low on air, sends it home
    /// first (<see cref="Threat"/>). The haul order on a mineral still stuck to the rock mines that one (and its like next
    /// to it) the same way.
    /// </summary>
    internal static partial class Mining
    {
        internal static Module Register() => new Module("採礦") { Sections = new[] { new SettingsSection("Mining", Settings.Load) } };

        internal static readonly Identifier OrderId = "cwpmine".ToIdentifier();
        private static readonly Identifier SubOption = "sub".ToIdentifier();

        /// <summary>&lt;Mining&gt;: the mining order.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>"Near me": this far from where the order was given (pixels; set in metres).</summary>
            public static float Range = 3000f;
            /// <summary>"Around the sub": this far from its hull.</summary>
            public static float SubRange = 5000f;
            /// <summary>A hostile this close to the miner: home first.</summary>
            public static float SafeDistance = 2000f;
            /// <summary>Free places it sets out with.</summary>
            public static int FreeSlots = 8;
            /// <summary>Plants too (picked by hand, no tool needed).</summary>
            public static bool Plants = true;
            /// <summary>A hostile with at most this much vitality is no reason to wait while the miner carries a weapon (0 = off).</summary>
            public static float Weak = 100f;
            /// <summary>Any fight (a turret firing, someone at a periscope) keeps the miners aboard, as before 2.18.2.</summary>
            public static bool CombatWait;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Range = r.Float("range", 30f, 5f, 150f) * 100f;
                SubRange = r.Float("subrange", 50f, 5f, 150f) * 100f;
                SafeDistance = r.Float("safedistance", 20f, 0f, 100f) * 100f;
                FreeSlots = r.Int("freeslots", 8, 0, 30);
                Plants = r.Bool("plants", true);
                Weak = r.Float("weak", 100f, 0f, 100000f);
                CombatWait = r.Bool("combatwait", false);
            }
        }

        internal static AIObjective Create(Character bot, AIObjectiveManager manager, Order order, float priorityModifier)
        {
            if (!Settings.Enabled) { return null; }
            var haul = new AIObjectiveHaul(bot, manager, priorityModifier);
            var old = Haul.Running(Haul.Mines, bot);
            if (old != null) { haul.TakeOver(old); }
            Haul.Mines[bot] = haul;
            var giver = order.OrderGiver;
            bool sub = order.Option == SubOption || giver == null || giver.Removed;
            haul.SiteKind = sub ? "sub" : "near";
            if (old != null && MineWait.Insists(old.Wait, old.SiteKind == haul.SiteKind, GameClock.Now)) { haul.Wait.Insist = true; }
            Vector2 at = giver?.WorldPosition ?? Vector2.Zero;
            haul.Mine(giver, sub
                ? i => OutsideHull(i.WorldPosition) < Settings.SubRange
                : i => Vector2.DistanceSquared(i.WorldPosition, at) < Settings.Range * Settings.Range,
                sub ? $"潛艇周圍 {Settings.SubRange / 100f:0} 公尺內" : $"{giver.DisplayName}附近 {Settings.Range / 100f:0} 公尺內");
            return haul;
        }

        /// <summary>How far outside our main sub's outline (0 inside it).</summary>
        private static float OutsideHull(Vector2 position)
        {
            var sub = Submarine.MainSub;
            if (sub == null) { return float.MaxValue; }
            Vector2 d = position - sub.WorldPosition;
            float dx = Math.Max(Math.Abs(d.X) - sub.Borders.Width / 2f, 0f);
            float dy = Math.Max(Math.Abs(d.Y) - sub.Borders.Height / 2f, 0f);
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        // ---------------- which minerals ----------------

        private const double ScanInterval = 10.0;
        private static List<Item> minerals => Mine.minerals;
        private static ref double nextScan => ref Mine.nextScan;

        /// <summary>Every mineral in the level, stuck to the rock or cut loose.</summary>
        internal static IEnumerable<Item> Minerals()
        {
            double now = GameClock.Now;
            if (now >= nextScan)
            {
                nextScan = now + ScanInterval;
                minerals.Clear();
                minerals.AddRange(Item.ItemList.Where(Escort.IsMineral));
            }
            return minerals.Where(i => !i.Removed && i.ParentInventory == null && i.CurrentHull == null && (i.Submarine == null));
        }

        /// <summary>This far before a mineral's middle its face lies (it sits half in the rock).</summary>
        private const float FaceOut = 40f;
        /// <summary>A bot cuts from about this far away.</summary>
        private const float StandOff = 140f;

        /// <summary>
        /// The mineral's face is in sight from here: nothing solid up to just in front of it. Vanilla's CanSeeTarget looks for its
        /// middle, which lies in the rock: a miner waited two minutes beside one it could have cut (12-24).
        /// </summary>
        internal static bool FaceInSight(Vector2 from, Vector2 mineral)
        {
            Vector2 back = from - mineral;
            if (back.LengthSquared() < FaceOut * FaceOut) { return true; }
            Vector2 front = mineral + Vector2.Normalize(back) * FaceOut;
            return Submarine.CheckVisibility(ConvertUnits.ToSimUnits(from), ConvertUnits.ToSimUnits(front), ignoreLevel: false, ignoreSubs: false, ignoreSensors: true) == null;
        }

        /// <summary>
        /// Where to cut a mineral from: open water on the side it looks out to, with room for a body and its face in sight, the nearest
        /// to the bot. Null: none found (rock all round, or no level).
        /// </summary>
        internal static OrderTarget StandSpot(Character bot, Item mineral)
        {
            var level = Level.Loaded;
            if (level == null || mineral == null) { return null; }
            Vector2 at = mineral.WorldPosition;
            Vector2? best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < 24; i++)
            {
                float angle = MathHelper.TwoPi * i / 24f;
                var out1 = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                var across = new Vector2(-out1.Y, out1.X) * 60f;
                Vector2 spot = at + out1 * StandOff;
                float distance = Vector2.DistanceSquared(spot, bot.WorldPosition);
                if (distance >= bestDistance) { continue; }
                if (level.IsPositionInsideWall(spot) || level.IsPositionInsideWall(spot + across) || level.IsPositionInsideWall(spot - across) || !FaceInSight(spot, at)) { continue; }
                best = spot;
                bestDistance = distance;
            }
            return best is Vector2 found ? new OrderTarget(found, null) : null;
        }

        /// <summary>Deeper than the suit it wears can take.</summary>
        internal static bool TooDeep(Character bot, Item item) =>
            !bot.IsImmuneToPressure && bot.CurrentHull == null && Level.Loaded != null &&
            Level.Loaded.GetRealWorldDepth(item.WorldPosition.Y) > bot.PressureProtection;
    }
}
