// contract 2.22.8 C0 (SPEC-2.22.8 §3.2, §4.3); body K2. The door arbiter: every publisher (DoorControl's flood and fire rules,
// PressureDoors, Recovery.Doors, Doorways.Patrol, BuddyAid, BattleDoors) states what it wants of a door with Want; Winner
// is DoorRules.Pick over this second's intents; Publish offers one DoorJob per door whose winner differs from its state.
// App/Wiring calls Publish once a second in the board phase (its own try and perf slot); App/BoardKinds defines BoardSpec,
// in force while BoardDecides (K2: <BoardFixes doorboard>). C0: no intents, no offers; the publishers run as in 2.22.7.
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K2): the doors' wants, one decision per door, one DoorJob offer per door.</summary>
    internal static class DoorIntents
    {
        /// <summary>The board decides the door jobs (K2: &lt;BoardFixes doorboard&gt; on). C0: false.</summary>
        internal static bool BoardDecides => false;

        /// <summary>The board-solved DoorJob spec (K2 fills it); in force while <see cref="BoardDecides"/>.</summary>
        internal static KindSpec BoardSpec() => new KindSpec(WorkKind.DoorJob)
        {
            Solver = KindSolver.Board,
            ParkCap = false,
            When = () => BoardDecides,
        };

        /// <summary>A publisher's want for <paramref name="door"/> this second (cleared each second). C0 stub: dropped.</summary>
        internal static void Want(Door door, in DoorIntent intent)
        {
        }

        /// <summary>This second's winning intent for <paramref name="door"/> (DoorRules.Pick); empty when none. C0 stub: empty.</summary>
        internal static DoorIntent Winner(Door door) => default;

        /// <summary>Publishes one DoorJob per door whose winner differs from its state (hot path: no LINQ, no allocation). C0 stub: nothing.</summary>
        internal static void Publish(double now)
        {
        }
    }
}
