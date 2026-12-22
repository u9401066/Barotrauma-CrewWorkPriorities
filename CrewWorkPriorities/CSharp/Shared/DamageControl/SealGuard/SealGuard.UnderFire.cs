// 2.25.2 (package F, <CombatFixes fightback>): which holes first while the ship is shot at. Holes by the time they leave (the
// clocks, as always), a room the ship can't do without (the guns that fight back, the reactor, the helm, the medicine) as if it had
// half of it; a hole that costs nothing waits behind them; and nobody welds in a room that is being hit right now while
// another hole can use the hand and this one can wait. Before, the board gave no inside weld at all while an enemy vessel was near
// (Dispatch.Denied read "nobody goes out" as "nobody welds": "剩 3 秒，沒人能去：封破洞@引擎艙：敵船在開火範圍內", 12-18).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The order of the rooms under fire.</summary>
    internal static partial class SealGuard
    {
        /// <summary>A room hit within this many seconds is being shot at (APPROX A-25.22: the 12-18 enemy fired four rounds a second in one salvo).</summary>
        private const double HitLately = 5.0;
        /// <summary>A vital room's clock counts this share.</summary>
        private const float VitalClock = 0.5f;
        /// <summary>A vital room lost within this many seconds has its welders counted against the guns.</summary>
        private const float VitalSoon = 60f;

        /// <summary>The vital rooms (looked up every few seconds: devices don't move).</summary>
        private static readonly HashSet<Hull> vital = new HashSet<Hull>();
        private static double vitalAt = double.NegativeInfinity;

        /// <summary>Under fire with the switch on.</summary>
        private static bool FightingBack => Gunnery.Balanced;

        /// <summary>A room the ship can't do without in this fight: a manned or reaching gun's controls, the reactor, the helm, the medicine.</summary>
        private static bool Vital(Hull hull)
        {
            double now = Timing.TotalTime;
            // R20 hold: the vital rooms' age
            if (now - vitalAt > 5.0)
            {
                vitalAt = now;
                vital.Clear();
                foreach (var r in ShipFacts.Reactors) { if (r?.Item?.CurrentHull is Hull core) { vital.Add(core); } }
                if (HelmWatch.MainHelm()?.Item.CurrentHull is Hull bridge) { vital.Add(bridge); }
                if (Submarine.MainSub is Submarine sub && Storage.MedicalHull(sub.WorldPosition) is Hull ward) { vital.Add(ward); }
                foreach (var g in Gunnery.Guns) { if (g.Controller?.Item?.CurrentHull is Hull post) { vital.Add(post); } }
            }
            return vital.Contains(hull);
        }

        /// <summary>The clock the rooms are sorted by: under fire a vital room's counts half.</summary>
        private static float OrderClock(Room r) => FightingBack && Vital(r.Hull) ? r.Clock * VitalClock : r.Clock;

        /// <summary>Within one clock step under fire: vital rooms, then rooms that cost something, then harmless holes (0 off, so the order is as before).</summary>
        private static int OrderKind(Room r) => !FightingBack ? 0 : Vital(r.Hull) ? 0 : float.IsInfinity(r.Clock) ? 2 : 1;

        /// <summary>
        /// Under fire: a room being hit gets no more welders this second (those at work there stay: Refresh) when its clock can wait (<see cref="Settings.Force"/>) and
        /// another room with holes isn't being hit. Never the only room, never one about to be lost.
        /// </summary>
        private static bool WaitsForSalvo(Room room)
        {
            if (!FightingBack || room.Clock < Settings.Force || !DamageControl.BrokenLately(room.Hull, HitLately)) { return false; }
            foreach (var other in rooms.Values) { if (other != room && other.Slots > 0 && !DamageControl.BrokenLately(other.Hull, HitLately)) { return true; } }
            return false;
        }

        /// <summary>The welders of last second who are on the leaks in this room now: a salvo doesn't pull them out half done.</summary>
        private static int AtWork(Room room)
        {
            int n = 0;
            foreach (var pair in allotted)
            {
                if (pair.Value == room && (pair.Key.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective is AIObjectiveFixLeaks or AIObjectiveFixLeak) { n++; }
            }
            return n;
        }

        /// <summary>Welders the vital rooms about to be lost need: the balance keeps that many off the guns (the last gun aside).</summary>
        internal static int VitalHands()
        {
            int n = 0;
            foreach (var room in rooms.Values) { if (room.Clock < VitalSoon && Vital(room.Hull)) { n += Math.Min(room.Gaps.Count, Math.Max(1, room.Cap)); } }
            return n;
        }
    }
}
