using Barotrauma;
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
    /// goes again, until nothing is left. A hostile close by or running low on air sends it home first. The haul order
    /// on a mineral still stuck to the rock mines that one (and its like next to it) the same way.
    /// </summary>
    internal static class Mining
    {
        internal static Module Register() => new Module("採礦") { Reset = Reset, Sections = new[] { new SettingsSection("Mining", Settings.Load) } };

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

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Range = r.Float("range", 30f, 5f, 150f) * 100f;
                SubRange = r.Float("subrange", 50f, 5f, 150f) * 100f;
                SafeDistance = r.Float("safedistance", 20f, 0f, 100f) * 100f;
                FreeSlots = r.Int("freeslots", 8, 0, 30);
                Plants = r.Bool("plants", true);
            }
        }

        internal static AIObjective Create(Character bot, AIObjectiveManager manager, Order order, float priorityModifier)
        {
            if (!Settings.Enabled) { return null; }
            var haul = new AIObjectiveHaul(bot, manager, priorityModifier);
            if (Haul.Running(Haul.Mines, bot) is AIObjectiveHaul old) { haul.TakeOver(old); }
            Haul.Mines[bot] = haul;
            var giver = order.OrderGiver;
            bool sub = order.Option == SubOption || giver == null || giver.Removed;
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
        private static readonly List<Item> minerals = new List<Item>();
        private static double nextScan;

        public static void Reset()
        {
            minerals.Clear();
            nextScan = 0;
        }

        /// <summary>Every mineral in the level, stuck to the rock or cut loose.</summary>
        internal static IEnumerable<Item> Minerals()
        {
            double now = Timing.TotalTime;
            if (now >= nextScan)
            {
                nextScan = now + ScanInterval;
                minerals.Clear();
                minerals.AddRange(Item.ItemList.Where(Escort.IsMineral));
            }
            return minerals.Where(i => !i.Removed && i.ParentInventory == null && i.CurrentHull == null && (i.Submarine == null));
        }

        /// <summary>Deeper than the suit it wears can take.</summary>
        internal static bool TooDeep(Character bot, Item item) =>
            !bot.IsImmuneToPressure && bot.CurrentHull == null && Level.Loaded != null &&
            Level.Loaded.GetRealWorldDepth(item.WorldPosition.Y) > bot.PressureProtection;

        internal static Character Threat(Character bot)
        {
            float range = Settings.SafeDistance;
            if (range <= 0f) { return null; }
            return Character.CharacterList.FirstOrDefault(c => c.Enabled && !c.IsIncapacitated && WorldState.IsHostile(c) && c.CurrentHull == null &&
                Vector2.DistanceSquared(c.WorldPosition, bot.WorldPosition) < range * range);
        }
    }
}
