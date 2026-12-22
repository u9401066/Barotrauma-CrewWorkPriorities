// 2.23.0 K4 (SPEC-2.23.0 §4). Vanilla never puts a carried crate down in a sensible place: another objective that needs the hands
// drops it where the bot stands (AIController.TakeItem, Ref R160), on a ladder or in a doorway too.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>2.23.0 (K4): an interrupted haul's crate is put down in a dry room, clear of doors and ladders, and stays remembered.</summary>
    internal static partial class BulkHaul
    {
        /// <summary>The bot may walk this long with the crate to a better spot than where it was called away (seconds); in an alarm it drops it at once.</summary>
        private const double SetDownWithin = 8.0;
        /// <summary>Clear of a door, a hatch or a ladder by this much (pixels).</summary>
        private const float Clearance = 120f;
        /// <summary>Doing something else this long with the crate in hand (the run still held): put it down (seconds).</summary>
        private const double AwayFor = 3.0;

        /// <summary>
        /// A crate in the hands of someone who isn't hauling any more (the run over, or outranked for <see cref="AwayFor"/> s) is put
        /// down: at once in an alarm or a fight, else at the first dry spot clear of doors and ladders, in 8 s wherever it is dry.
        /// Never in deep water or on a ladder.
        /// </summary>
        private static void SetDownIfLeft(Haul h, double now)
        {
            var holder = h.Leaving;
            if (holder == null && h.Bot != null && h.Run != null && !h.Run.Working && h.Crate?.GetRootInventoryOwner() == h.Bot)
            {
                if (double.IsNaN(h.Run.AwaySince)) { h.Run.AwaySince = now; }
                if (now - h.Run.AwaySince < AwayFor) { return; } // R20 hold: outranked for a moment only
                holder = h.Bot;
            }
            else if (h.Run != null) { h.Run.AwaySince = double.NaN; }
            if (holder == null) { return; }
            if (h.Crate == null || h.Crate.Removed || holder.Removed || h.Crate.GetRootInventoryOwner() != holder)
            {
                h.Leaving = null;
                return;
            }
            bool hurry = StationAlarm.On || !ShipMode.Gate(ShipGate.Chores) || holder.IsIncapacitated;
            double since = h.Leaving != null ? h.LeavingSince : h.Run.AwaySince;
            if (!Dry(holder) || (!hurry && now - since < SetDownWithin && !Clear(holder))) { return; }
            PutDown(h, holder);
            Log.Key(LogArea.Logistics, $"[CWP {Tag}] {holder.Name} 先把{h.Crate.Name}放在 {Storage.HullName(holder.CurrentHull)}（箱裡 {h.Load.Count} 件）{(h.Over ? "" : "，等一下再搬")}", Color.LightBlue);
            h.Leaving = null;
        }

        /// <summary>The crate leaves its hands and lies beside it.</summary>
        internal static void PutDown(Haul h, Character holder) => h.Crate.Drop(holder);

        /// <summary>Standing in a room of home with a dry floor, no fire, on no ladder.</summary>
        private static bool Dry(Character c) =>
            c.CurrentHull is Hull hull && HomeScope.IsHome(c.Submarine) && !c.IsClimbing && !c.AnimController.InWater && hull.WaterPercentage < 10f && hull.FireSources.Count == 0;

        /// <summary>No door, hatch or ladder close by.</summary>
        private static bool Clear(Character c) => ClearOf(c.CurrentHull, c.WorldPosition);

        /// <summary>The spot is clear of the room's doors, hatches and ladders.</summary>
        private static bool ClearOf(Hull hull, Vector2 at)
        {
            foreach (var gap in hull.ConnectedGaps)
            {
                if (gap.ConnectedDoor != null && Vector2.Distance(gap.WorldPosition, at) < Clearance) { return false; }
            }
            foreach (var ladder in Ladder.List)
            {
                if (ladder.Item.Submarine == hull.Submarine && Math.Abs(ladder.Item.WorldPosition.X - at.X) < Clearance / 2f &&
                    Math.Abs(ladder.Item.WorldPosition.Y - at.Y) < ladder.Item.Rect.Height / 2f + Clearance) { return false; }
            }
            return true;
        }

        /// <summary>A waypoint of the room near <paramref name="at"/>, clear of doors and ladders (the room itself when it has none): where a crate goes back to.</summary>
        internal static ISpatialEntity SpotNear(Hull room, Vector2 at)
        {
            WayPoint best = null;
            float bestDistance = float.MaxValue;
            foreach (var w in WayPoint.WayPointList)
            {
                if (w.CurrentHull != room || w.Ladders != null || w.ConnectedDoor != null) { continue; }
                float d = Vector2.Distance(w.WorldPosition, at) + (ClearOf(room, w.WorldPosition) ? 0f : 1000f);
                if (d >= bestDistance) { continue; }
                best = w;
                bestDistance = d;
            }
            return (ISpatialEntity)best ?? room;
        }
    }
}
