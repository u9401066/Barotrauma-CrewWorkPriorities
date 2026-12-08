using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Plain facts about our sub, known to anyone or not: which holes are leaks, which reactors run too hot.</summary>
    internal static class ShipFacts
    {
        /// <summary>Actually feeding the grid: on, fuelled, fission and turbine both up.</summary>
        public static bool IsProducing(Reactor reactor) =>
            reactor.PowerOn && reactor.AvailableFuel > 0f && reactor.FissionRate > 1f && reactor.TurbineOutput > 1f;

        /// <summary>Above the optimal range a fire starts within seconds; above the allowed range the meltdown timer runs.</summary>
        public static bool IsOverheating(Reactor reactor) =>
            reactor.PowerOn && (reactor.TemperatureCritical || (OptimalTemperature?.GetValue(reactor) is Vector2 optimal && reactor.Temperature > optimal.Y));

        private static readonly FieldInfo OptimalTemperature = AccessTools.Field(typeof(Reactor), "optimalTemperature");
        /// <summary>Our working sub's reactors (collected by <see cref="WorldState.Refreshed"/>, with the power grid).</summary>
        internal static readonly List<Reactor> Reactors = new List<Reactor>();

        public static bool IsBreach(Gap gap) => IsLeak(gap) && !gap.IsRoomToRoom;

        /// <summary>
        /// A hole in a wall of our crew sub a welder can fix (vanilla FixLeaks rules): wall sections linked to no room never
        /// count. Stays the sub's (damage control's counts and clocks read it); our station's holes are <see cref="IsLeakAt"/>.
        /// </summary>
        public static bool IsLeak(Gap gap) => Weldable(gap) && WorldState.IsCrewSub(gap.Submarine);

        /// <summary>
        /// A weldable hole of one home place (2.20.6, for the station's own damage assessment): the sub's are exactly
        /// <see cref="IsLeak"/>'s, our station's are the station's (whether or not it is joined), and away is nobody's.
        /// </summary>
        internal static bool IsLeakAt(Gap gap, HomePlace place) =>
            place != HomePlace.Away && Weldable(gap) && HomeScope.PlaceOf(gap.Submarine) == place;

        /// <summary>
        /// A docking hatch's door (the port's own door, or one linked to a docking port): while our station is joined it is
        /// the passage between the two home places, never shut to hold back water or fire (it would strand people).
        /// </summary>
        internal static bool IsDockingDoor(Door door) =>
            door?.Item != null && (door.Item.linkedTo.Any(l => l is Item i && i.GetComponent<DockingPort>() != null) || DockingPort.List.Any(p => p != null && p.Door == door));

        /// <summary>A door damage control may shut at home: one of home's (<see cref="HomeScope.IsHome"/>), not the docking hatch while our station is joined.</summary>
        internal static bool HomeDoor(Door door) =>
            door?.Item != null && !door.Item.Removed && HomeScope.IsHome(door.Item.Submarine) && !(HomeScope.Joined && IsDockingDoor(door));

        /// <summary>The physical part of a leak: a wall's gap (not a door's), open, in a wall that can be damaged, linked to a room.</summary>
        private static bool Weldable(Gap gap) =>
            gap.ConnectedWall != null && gap.ConnectedDoor == null && gap.Open > 0f && gap.ConnectedWall.MaxHealth > 0f && gap.linkedTo.Any(l => l != null);
    }
}
