// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §14). Frozen after C0: the integrator owns every 2.22.2 Fixes part; K2 reads
// lives/layers/risk/paths/events/deadletter/shadowappraise/record/helmhold, K4 reads damageboard/jobs. <BoardFixes> in
// priorities.xml (written by C0 with its note). cwp_board legacy turns every switch off for the round (Fixes.LegacyRound).
namespace CrewWorkPriorities
{
    /// <summary>&lt;BoardFixes&gt; (2.22.2): the board's economics in lives, the layered solve, risk, real paths, events, dead letters, the damage board, the job pilot.</summary>
    internal static partial class Fixes
    {
        /// <summary>lives (K2, §4): a cell is worth expected lives (now against later) minus risk, absence, stock and time; off: the base points bid.</summary>
        public static readonly Switch Lives = Add("BoardFixes", "lives", true, "以條命計價");
        /// <summary>layers (K2, §5): Life, then Ship, then Rest, each an exact Hungarian solve; off: one solve, tethers first.</summary>
        public static readonly Switch Layers = Add("BoardFixes", "layers", true, "人命→船→其他分層");
        /// <summary>risk (K2/K4, §4.4, §4.7): the rescuer's own risk on the route and at the site, its caps, and the abort when it rises.</summary>
        public static readonly Switch Risk = Add("BoardFixes", "risk", true, "自身風險與上限");
        /// <summary>paths (K2, §6): walking times from vanilla's own path finder (cached per room pair); off: the hull graph's walking model.</summary>
        public static readonly Switch Paths = Add("BoardFixes", "paths", true, "原版真實路徑");
        /// <summary>events (K2, §7.2): the board solves when something changed (or solvemax seconds passed); off: every second.</summary>
        public static readonly Switch Events = Add("BoardFixes", "events", true, "有事才重算");
        /// <summary>deadletter (K2, §7.1): a Life or Ship task with a clock that nobody can reach in time is named in red with its reason.</summary>
        public static readonly Switch DeadLetter = Add("BoardFixes", "deadletter", true, "死信點名");
        /// <summary>damageboard (K4, §3.3): the board picks who seals, repairs and pumps (needs &lt;ActuatorFixes damage&gt;); off: the dispatch picks.</summary>
        public static readonly Switch DamageBoard = Add("BoardFixes", "damageboard", true, "損管由工作板決定");
        /// <summary>jobs (K4, §3.4): the ammo keeper's and the recharge's trips are board jobs; off: each picks its own bot.</summary>
        public static readonly Switch Jobs = Add("BoardFixes", "jobs", true, "搬運試點上板");
        /// <summary>shadowappraise (K2, §3.5): every owner's pick is appraised by the board, read-only (派工比對).</summary>
        public static readonly Switch ShadowAppraise = Add("BoardFixes", "shadowappraise", true, "派工比對");
        /// <summary>helmhold (K2, §22): the helm's holder keeps it unless down, unfit, ordered or escaping, with a grace; a player in another vessel is no suit clock.</summary>
        public static readonly Switch HelmHold = Add("BoardFixes", "helmhold", true, "掌舵不亂換手");
        /// <summary>record (K2, §8, default off): one JSON line per solve to ModConfigs/CrewWorkPriorities/board/ for the replay tool.</summary>
        public static readonly Switch Record = Add("BoardFixes", "record", false, "錄製求解");
        /// <summary>poststakes (2.22.4 K4, §3.7): in Combat mode the gun and helm offers carry a Ship stake (crew aboard × share); off: the 2.22.3 stakes.</summary>
        public static readonly Switch BoardPostStakes = Add("BoardFixes", "poststakes", true, "戰鬥時砲位與舵位有份量");
        /// <summary>
        /// jobswave2 (2.22.7 C0, SPEC-2.22.7 §3.7, §4.4; K2 and every wave-2 owner; Restore; read at the round start, D-7.13): the
        /// logistics chores (storage, sweeping, tidying, empties, upkeep, fabrication, lending, refuel, recharge, extinguishers,
        /// turret ammo, sidearms, the armory, husk cures, combat gear, the ledger's moves and crafts) are board jobs run by one
        /// executor. Off: each owner's 2.22.6 claim, tagged "// R34 legacy jobswave2".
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
        /// the work board chooses: weld from inside, weld from outside, or throw a foam grenade. Off: outside welding and
        /// foam are separate errands.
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
        /// <summary>solvemax (K2): the longest time (seconds) without a solve while events is on.</summary>
        public static readonly Number SolveMax = AddNumber("BoardFixes", "solvemax", 5f, 1f, 60f);
        /// <summary>pathsperframe (K2): vanilla path searches the path cache may start per frame.</summary>
        public static readonly Number PathsPerFrame = AddNumber("BoardFixes", "pathsperframe", 2f, 1f, 10f);
    }
}
