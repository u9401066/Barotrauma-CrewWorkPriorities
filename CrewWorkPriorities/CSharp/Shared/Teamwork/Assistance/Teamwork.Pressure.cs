using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Move an exposed casualty through a usable doorway before waiting for a distant suit or a bed.</summary>
    internal static partial class Teamwork
    {
        private const float EscapeWindow = 12f;

        internal static bool PressureEmergency(bool down, bool protectedPatient, bool pressure, float seconds) =>
            down && !protectedPatient && (pressure || seconds <= EscapeWindow);

        internal static bool PressureEmergency(Character p) =>
            p is { Removed: false, IsDead: false, CurrentHull: Hull room } &&
            PressureEmergency(p.IsIncapacitated, p.IsProtectedFromPressure, room.LethalPressure > 0f, SuitRun.KnownLethal(room));

        /// <summary>Only a rescuer already wearing suitable gear and breathing air can enter or stay in the pressure zone.</summary>
        internal static bool PressureReady(Character bot) =>
            WorldState.IsAble(bot) && bot.IsProtectedFromPressure && HumanAIController.HasDivingSuit(bot, 0f, true, true);

        internal static bool PressureRoute(bool protectedHelper, bool door, bool clear, bool stable) =>
            protectedHelper && door && clear && stable;

        private static bool ClearForCarry(Hull room)
        {
            if (room == null || room.Removed || room.FireSources.Count != 0) { return false; }
            foreach (var e in WorldState.Intruders)
            {
                if ((e.CurrentHull ?? e.AnimController?.CurrentHull) == room && HomeScope.HostileHere(e)) { return false; }
            }
            return true;
        }

        /// <summary>Only a direct exit. A straight-line distance through a wall or a route through another crush zone is no escape.</summary>
        private static bool OpenForCarry(Hull from, Gap gap) =>
            gap != null && !gap.Removed && gap.IsRoomToRoom && HullChart.Passable(gap) &&
            (gap.ConnectedDoor == null || HullChart.DoorSide(gap.ConnectedDoor, from));

        private static bool AdjacentPassage(Hull from, Hull to)
        {
            if (from == null || to == null || from.Submarine != to.Submarine) { return false; }
            if (from == to) { return true; }
            foreach (var gap in from.ConnectedGaps)
            {
                if (OpenForCarry(from, gap) && gap.linkedTo.Contains(to)) { return true; }
            }
            return false;
        }

        private static bool StableExit(Hull room) =>
            Safe(room) && SuitRun.KnownLethal(room) > EscapeWindow && OutsideRescue.Settled(room);

        /// <summary>Repeated at grant and while holding. A blocked doorway or a lost suit invalidates the route.</summary>
        internal static bool CanEvacuate(Character helper, Character patient, Hull exit)
        {
            var here = patient?.CurrentHull;
            if (helper == null || exit == null || exit == here || !ClearForCarry(here)) { return false; }
            bool holding = helper.SelectedCharacter == patient && patient.SelectedBy == helper;
            if (!holding && helper.CurrentHull != here && !Awareness.Knows(helper, Awareness.Kind.Patient, patient)) { return false; }
            if (helper.AIController is not HumanAIController ai || ai.UnreachableHulls?.Contains(exit) == true) { return false; }
            if (!holding && helper.CurrentHull != here && ai.UnreachableHulls?.Contains(here) == true) { return false; }
            return PressureRoute(PressureReady(helper), (holding || AdjacentPassage(helper.CurrentHull, here)) && AdjacentPassage(here, exit),
                ClearForCarry(helper.CurrentHull), StableExit(exit));
        }

        internal static Hull PressureExit(Character patient)
        {
            var here = patient?.CurrentHull;
            if (!ClearForCarry(here) || Surgery.Operating(patient) || Surgery.SurgeryStatesOn(patient)) { return null; }
            Hull best = null;
            float closest = float.PositiveInfinity;
            foreach (var gap in here.ConnectedGaps)
            {
                if (!OpenForCarry(here, gap)) { continue; }
                foreach (var linked in gap.linkedTo)
                {
                    if (linked is not Hull room || room == here || room.Submarine != here.Submarine || !StableExit(room)) { continue; }
                    if (!Patients.TransferAllowed(Patients.StaysInPlace(patient), here, room)) { continue; }
                    float distance = Vector2.DistanceSquared(patient.WorldPosition, gap.WorldPosition);
                    if (distance >= closest) { continue; }
                    closest = distance;
                    best = room;
                }
            }
            return best;
        }

        /// <summary>Pressure, not organ damage, sets the deadline when the hull is about to flood.</summary>
        internal static float PressureClock(float medical, float forecast) =>
            Math.Min(medical, Math.Max(1f, Math.Min(EscapeWindow, forecast)));

        /// <summary>Keep an eligible nearby carrier on the evacuation bid. A distant suit remains a fallback for another hand.</summary>
        internal static bool PreferCarry(Character bot, Character patient) =>
            Settings.Enabled && Settings.Stretcher && CarryOnBoard && !WorldState.IsCaregiver(bot) &&
            WorkFeed.TryGet(new WorkKey(WorkKind.Carry, patient.ID), out var carry) && carry.IsLive &&
            CanEvacuate(bot, patient, PressureExit(patient));

        internal static bool PressureCarryRunning(Character patient) =>
            patient != null && carries.TryGetValue(patient.ID, out var c) &&
            CarryRunning($"stretcher:{patient.ID}", c.Helper) && PressureReady(c.Helper);

        internal static bool CarryReportCurrent(bool alive, bool helpless, bool running) => alive && helpless && running;

        internal static bool KeepCareRoom(bool safe, bool inPlace, bool treatmentRoom) => safe && (inPlace || treatmentRoom);
    }
}
