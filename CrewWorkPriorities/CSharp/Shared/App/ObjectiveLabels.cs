// 2.22.2 K4 (SPEC-2.22.2.md §2.7 "Labels", M7): the table of crew-list labels for CWP's own objectives. App names the
// features; Board/Execution/Labels.cs stamps (connected in BoardKinds.Connect). Every label is an order prefab: vanilla's
// (Content/Orders.xml: rescue, inspectnoises, return, cleanupitems, loaditems, refuelitems, getitem, deconstructitems,
// fixleaks, repairsystems, pumpwater) or CWP's hidden ones (CrewWorkPriorities/Orders.xml: cwpcarry, cwpdoor, cwpstandby,
// cwpretreat). Ref R20: the client draws AIObjective.GetSprite(identifier, option, target) from the order
// prefab's symbol (BarotraumaClient/ClientSource/Characters/AI/Objectives/AIObjective.cs:9-29, v1.15.40.0).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Which crew-list label each of CWP's own objectives carries (SPEC-2.22.2 §2.7's table; empty: none).</summary>
    internal static class ObjectiveLabels
    {
        /// <summary>Vanilla's order: rescue.</summary>
        internal static readonly Identifier Rescue = "rescue".ToIdentifier();
        /// <summary>Vanilla's order: inspect noises.</summary>
        internal static readonly Identifier Inspect = "inspectnoises".ToIdentifier();
        /// <summary>Vanilla's order: return.</summary>
        internal static readonly Identifier Return = "return".ToIdentifier();
        /// <summary>Vanilla's order: clean up items.</summary>
        internal static readonly Identifier Cleanup = "cleanupitems".ToIdentifier();
        /// <summary>Vanilla's order: load items.</summary>
        internal static readonly Identifier Load = "loaditems".ToIdentifier();
        /// <summary>Vanilla's order: refuel items.</summary>
        internal static readonly Identifier Refuel = "refuelitems".ToIdentifier();
        /// <summary>Vanilla's order: get item.</summary>
        internal static readonly Identifier GetItem = "getitem".ToIdentifier();
        /// <summary>Vanilla's order: deconstruct items.</summary>
        internal static readonly Identifier Deconstruct = "deconstructitems".ToIdentifier();
        /// <summary>Vanilla's order: fix leaks.</summary>
        internal static readonly Identifier FixLeaks = "fixleaks".ToIdentifier();
        /// <summary>Vanilla's order: repair systems.</summary>
        internal static readonly Identifier Repair = "repairsystems".ToIdentifier();
        /// <summary>Vanilla's order: pump water.</summary>
        internal static readonly Identifier Pump = "pumpwater".ToIdentifier();
        /// <summary>CWP's hidden order: carrying a patient.</summary>
        internal static readonly Identifier Carry = "cwpcarry".ToIdentifier();
        /// <summary>CWP's hidden order: a door job.</summary>
        internal static readonly Identifier Door = "cwpdoor".ToIdentifier();
        /// <summary>CWP's hidden order: standing by.</summary>
        internal static readonly Identifier Standby = "cwpstandby".ToIdentifier();
        /// <summary>CWP's hidden order: getting out of a hazard.</summary>
        internal static readonly Identifier Retreat = "cwpretreat".ToIdentifier();

        /// <summary>
        /// The label of a CWP objective (Labels.For): by its type, then a CWP trip by its purpose (Managed), then a home job by
        /// its lease's task; empty for anything else (an order's objective keeps its order's identifier; a type nobody
        /// listed keeps its own).
        /// </summary>
        internal static Identifier For(AIObjective o) => o switch
        {
            AIObjectiveOutsideRescue => Rescue,
            AIObjectiveInvestigate => Inspect,
            AIObjectiveComeAboard or AIObjectiveGoAboard => Return,
            AIObjectiveOutsideWeld => FixLeaks,
            AIObjectiveToBed => Carry,
            AIObjectiveDoor => Door,
            AIObjectiveStandBy or AIObjectiveSeekCare or AIObjectiveRounds => Standby,
            AIObjectiveLeaveFire or AIObjectiveLeaveBlast or AIObjectiveLeaveHazard or AIObjectiveAirPocket => Retreat,
            AIObjectiveDeliver => GetItem,
            AIObjectiveHarborCarry => HomeLabel(o),
            AIObjectiveCleanRoom => Cleanup, // 2.23.0 K3
            _ => Executor.Trips.TryGet(o, out var info) ? TripLabel(info.Kind) : Identifier.Empty,
        };

        /// <summary>A CWP trip's label by its purpose: tidying and stowing, loading, refuelling and recharging, anything else.</summary>
        internal static Identifier TripLabel(GearKind kind) => kind switch
        {
            GearKind.Clear or GearKind.Stow or GearKind.Return => Cleanup,
            GearKind.Ammo or GearKind.Load or GearKind.Stock => Load,
            GearKind.Fuel => Refuel,
            _ => GetItem,
        };

        /// <summary>A home-port carry by its lease's task (2.22.1's Restock/Deliver): tidying, deconstructing, else fetching.</summary>
        private static Identifier HomeLabel(AIObjective o)
        {
            var leases = Executor.LeasesOf(o);
            if (leases == null) { return GetItem; }
            for (int i = 0; i < leases.Count; i++)
            {
                switch (HomeTasks.Of(leases[i].Key))
                {
                    case HomeTask.Tidy or HomeTask.Surplus or HomeTask.Return: return Cleanup;
                    case HomeTask.Decon: return Deconstruct;
                    case HomeTask.None: continue;
                    default: return GetItem;
                }
            }
            return GetItem;
        }
    }
}
