// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §14). Frozen after C0: the integrator owns every 2.22.2 Fixes part; K2 reads
// lives/layers/risk/paths/events/deadletter/shadowappraise/record/helmhold, K4 reads damageboard/jobs. <BoardFixes> in
// priorities.xml (written by C0 with its note). 2.22.9: cwp_board legacy is retired.
namespace CrewWorkPriorities
{
    /// <summary>&lt;BoardFixes&gt; (2.22.2): the board's economics in lives, the layered solve, risk, real paths, events, dead letters, the damage board, the job pilot.</summary>
    internal static partial class Fixes
    {
        /// <summary>record (K2, §8, default off): one JSON line per solve to ModConfigs/CrewWorkPriorities/board/ for the replay tool.</summary>
        public static readonly Switch Record = Add("BoardFixes", "record", false, "錄製求解");
        /// <summary>
        /// jobswave2 (2.22.7 C0, SPEC-2.22.7 §3.7, §4.4; K2 and every wave-2 owner; Restore; read at the round start, D-7.13): the
        /// logistics chores (storage, sweeping, tidying, empties, upkeep, fabrication, lending, refuel, recharge, extinguishers,
        /// turret ammo, sidearms, the armory, husk cures, combat gear, the ledger's moves and crafts) are board jobs run by one
        /// executor. Off: each owner's 2.22.6 claim, tagged "// R36 kept jobswave2 2.22.10".
        /// </summary>
        public static readonly Switch BoardJobsWave2 = Add("BoardFixes", "jobswave2", true, "雜務第二波上板");
        /// <summary>
        /// fireboard (2.22.8 C0, SPEC-2.22.8 §3.1; K1; Restore; applies next round): Each burning room asks for as many
        /// hands as the fire needs (the second and third count half and a quarter); someone who cannot leave a burning room
        /// makes it a life task. Off: the old fire team picks its own members.
        /// </summary>
        public static readonly Switch FireBoard = Add("BoardFixes", "fireboard", true, "救火隊由工作板決定");
        /// <summary>
        /// doorboard (2.22.8 C0, SPEC-2.22.8 §3.2-§3.5; K2; Restore; applies next round): Flooding, fire, pressure doors,
        /// reopening after an incident, the door patrol and freeing a stuck person: each door keeps one decision and one
        /// writer, and a door a player just moved is left alone. Off: each feature opens and shuts doors itself.
        /// </summary>
        public static readonly Switch DoorBoard = Add("BoardFixes", "doorboard", true, "門的工作由工作板決定");
        /// <summary>
        /// reactorowner (2.22.8 C0, SPEC-2.22.8 §3.7; K3; Restore; applies next round): Overheating, no power, swapping
        /// fuel rods and putting the reactor back on automatic are all done by the same crew member, who gives way when a
        /// breach or a fire is more urgent. A player's order always comes first. Off: the four old owners.
        /// </summary>
        public static readonly Switch BoardReactorOwner = Add("BoardFixes", "reactorowner", true, "反應爐只有一個主人");
        /// <summary>
        /// weldboard (2.22.8 C0, SPEC-2.22.8 §3.9; K4 (foam: K1); Restore; applies next round): When a breach is sealed,
        /// the work board chooses: weld from inside, weld from outside, or throw a foam grenade. Off: outside welding is
        /// a separate errand and nobody throws foam (2.27.0: the errand that threw it is gone).
        /// </summary>
        public static readonly Switch WeldBoard = Add("BoardFixes", "weldboard", true, "船外焊補和泡沫上板");
        /// <summary>
        /// helpboard (2.22.8 C0, SPEC-2.22.8 §3.6; K4; Restore; applies next round): Taking over a station, bringing
        /// supplies, sharing ammo and clearing a path: the work board picks who goes. Off: each picks its own helper.
        /// </summary>
        public static readonly Switch HelpBoard = Add("BoardFixes", "helpboard", true, "協作雜務上板");
        /// <summary>
        /// dockhulls (2.22.8 C0, FIXPLAN-1218 §3.1 8S-3; K6; Restore; applies now): A docking passage's temporary rooms can
        /// share a number with another room; the hull chart keeps them apart so routes through the dock work. Off: rooms
        /// are told apart by their number only.
        /// </summary>
        public static readonly Switch BoardDockHulls = Add("BoardFixes", "dockhulls", true, "港口通道房間不撞號");
        /// <summary>
        /// dockscope (2.22.10 review invariants-3 / experience-9; Feature; applies now): docked at our station and calm, a crew
        /// sub's upkeep and chores are bid on by the bots aboard first; the station bots bid only when none of those can do it
        /// (APPROX A-10.10). Off: every bot that passes the free test bids (no scope).
        /// </summary>
        public static readonly Switch DockScope = Add("BoardFixes", "dockscope", true, "停靠時船上雜事先給船上的人");
        /// <summary>solvemax (K2): the longest time (seconds) without a solve while events is on.</summary>
        public static readonly Number SolveMax = AddNumber("BoardFixes", "solvemax", 5f, 1f, 60f);
        /// <summary>pathsperframe (K2): vanilla path searches the path cache may start per frame.</summary>
        public static readonly Number PathsPerFrame = AddNumber("BoardFixes", "pathsperframe", 2f, 1f, 10f);
    }
}
