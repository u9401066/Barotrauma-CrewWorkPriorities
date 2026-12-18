// contract 2.22.5 C0 (ROADMAP §3.9 / §4.2 "Mirrors", SPEC-2.22.4 cut item 1 carried into 2.22.5). The enums are frozen
// (append only). Pure: BCL and this mod's Domain types only.
// 2.22.5 K3: the table, read from AIObjectiveFuelWatch's State writes. Step writes Stage or Near every frame while not
// recalled (a rod staged and not in hand: Stage; else Near), Recall when recalled and out of reach of the reactor, Hold when
// recalled and at it; DoSwap writes Swapped (from Hold on time, from any working state through SwapEarly when the bot is
// called away at the reactor with the rod in hand); Restage writes Stage (ReactorFuel.StageRod and SyncObjective, from any
// state). The recall can be cleared without a swap (ReactorFuel.WardenTick), so Recall and Hold go back to Stage or Near.
// While Swapped, Step returns at once and SwapEarly refuses, so Swapped leaves only by Restage (or the lease ending): the
// moves Swapped → Near, Recall, Hold are ignored. Near is the Ground state (D10: idling in leash-checked work or in the
// reactor's room for as long as the rod lasts is its normal state, so Hysteresis.WardenNearHorizon is no longer read);
// Stage, Recall, Hold and Swapped are Watched with the horizons in Hysteresis (checked against ReactorFuel.Warden*: the
// leash is 10-120 s and the margin 5-60 s, so a recall walk is minutes at most (Recall 300); the hold waits for the swap
// point, at most the leash plus the margin at the planned burn, longer only when the burn drops (Hold 900); a rod not picked
// up within NoRodFor 15 s of need is the reactor fuel's own stuck case, the pickup a walk (Stage 600); after a swap the
// reactor fuel decides within its 1 s tick (Swapped 60)).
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

        /// <summary>
        /// The spec (2.22.5 K3, the moves AIObjectiveFuelWatch makes; see the file's head): the four working states move
        /// freely among themselves and into Swapped; Swapped leaves only for Stage (Restage); any state ends.
        /// </summary>
        public static MachineSpec<WardenStep, WardenStepEvent> Spec()
        {
            var b = MachineSpec<WardenStep, WardenStepEvent>.Define(Name, WardenStep.Stage)
                .Watched(WardenStep.Stage, Words[(int)WardenStep.Stage], Hysteresis.WardenStageHorizon)
                .Ground(WardenStep.Near, Words[(int)WardenStep.Near])
                .Watched(WardenStep.Recall, Words[(int)WardenStep.Recall], Hysteresis.WardenRecallHorizon)
                .Watched(WardenStep.Hold, Words[(int)WardenStep.Hold], Hysteresis.WardenHoldHorizon)
                .Watched(WardenStep.Swapped, Words[(int)WardenStep.Swapped], Hysteresis.WardenSwappedHorizon)
                .Terminal(WardenStep.Ended, Words[(int)WardenStep.Ended]);
            for (int s = 0; s <= (int)WardenStep.Hold; s++)
            {
                for (int t = 0; t <= (int)WardenStep.Swapped; t++)
                {
                    if (s == t) { b.Ignore((WardenStep)s, (WardenStepEvent)t, "已在這個狀態"); }
                    else { b.On((WardenStep)s, (WardenStepEvent)t, (WardenStep)t); }
                }
            }
            b.On(WardenStep.Swapped, WardenStepEvent.ToStage, WardenStep.Stage)
                .Ignore(WardenStep.Swapped, WardenStepEvent.ToSwapped, "已在這個狀態")
                .Ignore(WardenStep.Swapped, WardenStepEvent.ToNear, "換好後每幀直接返回，只會重新拿棒或結束")
                .Ignore(WardenStep.Swapped, WardenStepEvent.ToRecall, "換好後每幀直接返回，只會重新拿棒或結束")
                .Ignore(WardenStep.Swapped, WardenStepEvent.ToHold, "換好後每幀直接返回，只會重新拿棒或結束");
            for (int s = 0; s <= (int)WardenStep.Swapped; s++) { b.On((WardenStep)s, WardenStepEvent.End, WardenStep.Ended); }
            return b.Build();
        }
    }
}
