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

        /// <summary>A hole in a wall a welder can fix (vanilla FixLeaks rules): wall sections linked to no room never count.</summary>
        public static bool IsLeak(Gap gap) =>
            gap.ConnectedWall != null && gap.ConnectedDoor == null && gap.Open > 0f && gap.ConnectedWall.MaxHealth > 0f &&
            gap.linkedTo.Any(l => l != null) && WorldState.IsCrewSub(gap.Submarine);
    }
}
