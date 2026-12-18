// contract 2.22.5 C0 (ROADMAP §3.9 / §4.2 "Mirrors", SPEC-2.22.4 cut item 1 carried into 2.22.5). Owner after fan-out: K3
// (the real table: read AIObjectiveFuelWatch's State writes and keep only the moves it makes, the rest an explicit
// ignore; the horizons in Hysteresis checked against ReactorFuel.Warden*; reported in NOTES-K3). The enums are frozen
// (append only). Pure: BCL and this mod's Domain types only. C0 table: permissive, so the checker passes at C0.
namespace CrewWorkPriorities
{
    /// <summary>The reactor warden's state as the read-only mirror sees it (FuelWatchState, plus the end). Start: Stage.</summary>
    internal enum WardenStep : byte
    {
        /// <summary>The next rod is still to be picked up.</summary>
        Stage,
        /// <summary>Nearby, leash-checked work or idling in the reactor's room.</summary>
        Near,
        /// <summary>Called back: on its way, fetching a reserved rod first.</summary>
        Recall,
        /// <summary>At the reactor with the next rod in hand, waiting for the swap point.</summary>
        Hold,
        /// <summary>Swapped; the reactor fuel decides what follows.</summary>
        Swapped,
        /// <summary>The warden's lease ended (terminal).</summary>
        Ended,
    }

    /// <summary>A state write of the warden objective, as the mirror's event (To&lt;state&gt;, or End).</summary>
    internal enum WardenStepEvent : byte
    {
        /// <summary>State = Stage.</summary>
        ToStage,
        /// <summary>State = Near.</summary>
        ToNear,
        /// <summary>State = Recall.</summary>
        ToRecall,
        /// <summary>State = Hold.</summary>
        ToHold,
        /// <summary>State = Swapped.</summary>
        ToSwapped,
        /// <summary>The warden's objective or lease ended.</summary>
        End,
    }

    /// <summary>
    /// 看守鏡像 (2.22.5, the 2.22.4 cut item 1): the reactor warden's states as a validated, read-only machine (an illegal
    /// write changes nothing in the warden: a problem line and a count, Board/Machines/Mirrors).
    /// </summary>
    internal static class WardenMirror
    {
        /// <summary>The machine's name in the journal.</summary>
        public const string Name = "顧爐";

        /// <summary>The words of each state, in <see cref="WardenStep"/> order (Ended last).</summary>
        private static readonly string[] Words = { "拿下一根", "附近待命", "叫回", "等換", "換好", "結束" };

        /// <summary>The I2 horizon of each working state (Watched), in <see cref="WardenStep"/> order.</summary>
        private static readonly float[] Horizons =
        {
            Hysteresis.WardenStageHorizon, Hysteresis.WardenNearHorizon, Hysteresis.WardenRecallHorizon,
            Hysteresis.WardenHoldHorizon, Hysteresis.WardenSwappedHorizon,
        };

        /// <summary>The spec (C0: permissive; K3 narrows it to the writes AIObjectiveFuelWatch makes).</summary>
        public static MachineSpec<WardenStep, WardenStepEvent> Spec()
        {
            var b = MachineSpec<WardenStep, WardenStepEvent>.Define(Name, WardenStep.Stage)
                .Terminal(WardenStep.Ended, Words[5]);
            for (int s = 0; s <= 4; s++) { b.Watched((WardenStep)s, Words[s], Horizons[s]); }
            for (int s = 0; s <= 4; s++)
            {
                for (int t = 0; t <= 4; t++)
                {
                    if (s == t) { b.Ignore((WardenStep)s, (WardenStepEvent)t, "已在這個狀態"); }
                    else { b.On((WardenStep)s, (WardenStepEvent)t, (WardenStep)t); }
                }
                b.On((WardenStep)s, WardenStepEvent.End, WardenStep.Ended);
            }
            return b.Build();
        }
    }
}
