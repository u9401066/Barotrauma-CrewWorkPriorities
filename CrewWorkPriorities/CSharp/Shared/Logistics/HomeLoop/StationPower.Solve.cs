// 2.23.0 K1 (review of the 12-21 round): what reaches each part of a power system. A battery between a generator and the devices
// passes on only what it is charged with once it is empty (Ref R212: PowerContainer.GridResolved adds draw x voltage x
// efficiency, MinMaxPowerOut scales the output down below 10 % charge): "負載 510 > 供電 252" behind a battery charging at 50 % of
// 500 kW, with a 400 kW generator in front of it. The rules are Domain/Home/PowerBook; here only the walk over the groups.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The station's power: the parts behind batteries.</summary>
    internal static partial class StationPower
    {
        /// <summary>A battery that gives into another part than the one that charges it.</summary>
        private sealed class Feeder
        {
            /// <summary>The battery.</summary>
            public Item Item;
            /// <summary>Where it is charged and where it gives (null: not wired there).</summary>
            public Group In, Out;
            /// <summary>Its charging as set and at most, what it draws now, its most output (kW), its efficiency.</summary>
            public float Rate, MaxRate, Draw, MaxOut, Efficiency;
            /// <summary>What it holds and can give at full output (kW·min, the last tenth left out).</summary>
            public float Usable;
            /// <summary>Its charging grows faster than its setting (a supercapacitor): no setting is advised.</summary>
            public bool Exponential;
        }

        /// <summary>A walk through batteries feeding batteries goes no deeper.</summary>
        private const int MostBatteries = 8;

        /// <summary>The batteries of this read.</summary>
        private static readonly List<Feeder> feeders = new List<Feeder>();

        /// <summary>
        /// What reaches a part for good (kW): its own sources (<paramref name="full"/>: the dry and stopped ones too) and what
        /// each battery giving into it passes on. A battery with both sides on the part adds nothing.
        /// </summary>
        private static float Supply(Group g, bool full, int depth = 0)
        {
            float sum = g.Running + (full ? g.Idle : 0f);
            if (depth >= MostBatteries) { return sum; }
            foreach (var f in feeders)
            {
                if (f.Out != g || f.In == null || f.In == g) { continue; }
                // The battery at its set rate (a full one draws nothing now), everything else on its grid as it is.
                float draw = f.In.Load + f.In.Recharge - f.Draw + f.Rate;
                sum += PowerBook.Through(f.Rate, Supply(f.In, full, depth + 1), draw, f.Efficiency, f.MaxOut);
            }
            return sum;
        }

        /// <summary>Per system its shortest part of our station (<see cref="Tight"/>) and its most crowded grid (<see cref="Crowd"/>).</summary>
        private static void Solve()
        {
            foreach (var f in feeders)
            {
                if (f.In != null) { f.In = Root(f.In); }
                if (f.Out != null) { f.Out = Root(f.Out); }
            }
            foreach (var g in groups.Values.Where(g => Root(g) == g).ToList())
            {
                var s = SystemOf(g);
                if (g.Ours && g.Load > 0f) { Tight(s, g); }
                if (g.Ours && PowerBook.Crowded(g.Running, g.Load, g.Recharge)) { Crowd(s, g); }
            }
        }

        /// <summary>The part becomes the system's shortest when it lacks more than the one so far.</summary>
        private static void Tight(PowerSystem s, Group g)
        {
            float supply = Supply(g, full: false), missing = g.Load - supply;
            if (s.Facts.TightLoad > 0f && missing <= s.Facts.TightLoad - s.Facts.TightSupply) { return; }
            s.Facts.TightLoad = g.Load;
            s.Facts.TightSupply = supply;
            s.Facts.TightFull = Supply(g, full: true);
            s.Batteries.Clear();
            s.RatePercent = 0;
            float usable = 0f, most = 0f, room = 0f, efficiency = 1f, set = 0f, max = 0f;
            bool settable = true;
            var charging = new HashSet<Group>();
            foreach (var f in feeders)
            {
                if (f.Out != g) { continue; }
                usable += f.Usable;
                if (f.In == null || f.In == g || Supply(f.In, full: true) <= 0f) { continue; }
                s.Batteries.Add(f.Item);
                most += Math.Min(f.MaxOut, f.MaxRate * f.Efficiency);
                efficiency = Math.Min(efficiency, f.Efficiency);
                (set, max) = (set + f.Rate, max + f.MaxRate);
                settable &= !f.Exponential;
                if (charging.Add(f.In)) { room += Math.Max(0f, Supply(f.In, full: true) - f.In.Load); }
            }
            s.TightMinutes = PowerBook.BatteryMinutes(usable, missing);
            s.SetPercent = (int)Math.Round(100f * set / Math.Max(1f, max));
            if (!settable || s.Batteries.Count == 0) { return; }
            int percent = PowerBook.RateFor(g.Load - g.Running - g.Idle, most, room, efficiency);
            if (percent > s.SetPercent) { s.RatePercent = percent; }
        }

        /// <summary>
        /// A grid with enough for its devices but not for its batteries' charging as well: the charging it has room for, and the
        /// least the parts behind those batteries need. No room for that least: charging less would starve them, so it isn't it.
        /// </summary>
        private static void Crowd(PowerSystem s, Group g)
        {
            float room = g.Running - g.Load, floor = 0f;
            foreach (var behind in feeders.Where(f => f.In == g && f.Out != null && f.Out != g).GroupBy(f => f.Out))
            {
                floor += Math.Max(0f, behind.Key.Load - behind.Key.Running) / Math.Max(0.01f, behind.Min(f => f.Efficiency));
            }
            if (floor > room || (s.Facts.Crowded && g.Recharge - room <= s.CrowdRecharge - s.CrowdRoom)) { return; }
            s.Facts.Crowded = true;
            (s.CrowdRunning, s.CrowdLoad, s.CrowdRecharge, s.CrowdRoom, s.CrowdFloor) = (g.Running, g.Load, g.Recharge, room, floor);
        }
    }
}
