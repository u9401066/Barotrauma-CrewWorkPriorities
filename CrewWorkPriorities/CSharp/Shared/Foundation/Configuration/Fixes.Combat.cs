// 2.21.3 R1 (fire coordination when crewmates fight hand to hand). <CombatFixes> in priorities.xml (the element, its
// notes and the Sections/Register/AreaWords entries in Fixes.cs are the integrator's). Read as Fixes.X.On / Fixes.X.Value.
// 2.22.2 K3: M1 removed the coordination's moves; their keys are retired (RetiredCombat, read by Fixes.Register).
namespace CrewWorkPriorities
{
    /// <summary>
    /// &lt;CombatFixes&gt;: fire coordination when crewmates fight hand to hand (2.21.3 A: since 2.22.2 only the stand-aside
    /// latch) and the 2.22.0.1/2.22.0.2 hotfixes. Every switch "false" (or a cwp_board legacy round) is 2.21.2's close
    /// combat: the zero-tolerance hold and nothing else.
    /// </summary>
    internal static partial class Fixes
    {
        /// <summary>standaside: non-combat roles don't go hand to hand with an armed boarder while someone shoots at it; tangled ones step out.</summary>
        public static readonly Switch StandAside = Add("CombatFixes", "standaside", true, "非戰鬥職務退開");
        /// <summary>standasideall (default off): step aside from every enemy, not only armed ones and husks.</summary>
        public static readonly Switch StandAsideAll = Add("CombatFixes", "standasideall", false, "對所有敵人都退開");
        /// <summary>
        /// gatecache (2.22.2 M3): the lane and blast verdict of a bot's shot is kept 0.1 s per (bot, enemy, weapon) instead of
        /// being worked out in every frame vanilla's UseWeapon runs; a round that leaves on a kept "clear" is tested again,
        /// and a friendly hit by the bot drops its verdict. Off: every frame tests anew (2.22.1).
        /// </summary>
        public static readonly Switch GateCache = Add("CombatFixes", "gatecache", true, "開火判斷快取");
        /// <summary>
        /// 2.22.2 (SPEC-2.22.2 M1, ADDENDUM §13 C4): the 2.21.3 fire-coordination keys that were removed with their code (melee
        /// assist, call-back, standoff, back-off, flank, retarget, holdsee). They are retired, not read: an old priorities.xml
        /// that still has one gets one "已移除" note, no typo warning. Never the hotfix keys (encounterteam, stay*, lanes).
        /// </summary>
        public static readonly string[] RetiredCombat =
        {
            "meleeassist", "assistrange", "meleestick", "callback", "callbackhurt", "standoff", "standoffrange", "backoff", "flank", "flanktime", "retarget", "holdsee",
        };
        /// <summary>
        /// encounterteam (2.22.0.1): both player teams count as ours only in a PvP round. Vanilla's enemy-sub missions put
        /// their sub in Submarine.MainSubs[1] too (SubmarineEncounterMission sets AnotherMainSub), so off (2.22.0) their Team2
        /// crew was taken for ours: armed, treated, never a threat.
        /// </summary>
        public static readonly Switch EncounterTeam = Add("CombatFixes", "encounterteam", true, "敵船任務的船員是敵人");
        /// <summary>
        /// stayinside (2.22.0.1): while an armed hostile craft is within stayrange or hit one of us lately, no bot at home
        /// leaves the hull for work that isn't life-critical (its path finder may not step outside; outside welding waits),
        /// and a bot already outside comes back in. Exempt: a player's order, an outside rescue, a bot cutting its way in.
        /// </summary>
        public static readonly Switch StayInside = Add("CombatFixes", "stayinside", true, "敵船開火不出艙");
        /// <summary>stayrange: an armed hostile craft whose hull is this close to ours (m, 10-300) holds the crew inside.</summary>
        public static readonly Number StayRange = AddNumber("CombatFixes", "stayrange", 80f, 10f, 300f);
        /// <summary>stayhold: seconds the hold lasts after the last sign of the craft (in range, or a hit on one of us from it).</summary>
        public static readonly Number StayHold = AddNumber("CombatFixes", "stayhold", 30f, 5f, 300f);
        /// <summary>
        /// stayholes (2.22.0.2): a held welder swimming at a breach in the outer wall (vanilla's RepairTool.CrewAIOperate
        /// steers it straight at the gap and sideways along it, no path involved) is turned back once its centre leaves the
        /// room's rectangle, instead of swimming out through the hole.
        /// </summary>
        public static readonly Switch StayHoles = Add("CombatFixes", "stayholes", true, "補破口不游出去");
        /// <summary>
        /// muzzlelanes (2.22.0.2): a turret of ours in use has a firing lane (<see cref="FiringLanes"/>); a bot out in the
        /// water in one tells a player at that turret, plans its way again (outside nodes in a lane cost like lethal
        /// pressure) and, unless out there for a reason, comes back aboard.
        /// </summary>
        public static readonly Switch MuzzleLanes = Add("CombatFixes", "muzzlelanes", true, "砲口射線不站人");
        /// <summary>lanerange: how far (m, 20-500) a lane counts for the crew's paths and calls (the shot guard checks the round's whole flight).</summary>
        public static readonly Number LaneRange = AddNumber("CombatFixes", "lanerange", 100f, 20f, 500f);
        /// <summary>lanewidth: a lane's half-width at the turret (m, 0.5-5), before the round's collider and blast are added.</summary>
        public static readonly Number LaneWidth = AddNumber("CombatFixes", "lanewidth", 1f, 0.5f, 5f);
        /// <summary>
        /// playerguard (2.22.0.2): a player's turret shot is held at the launch while one of our crew is in front of the
        /// muzzle (no ammo, no power spent), and the player is told who; the next try after the lane clears fires.
        /// </summary>
        public static readonly Switch PlayerGuard = Add("CombatFixes", "playerguard", true, "玩家開砲防誤傷");
        /// <summary>turretlane (2.22.0.2): a managed bot gunner's shot is checked again at the launch, along the barrel as it is, the round's whole flight.</summary>
        public static readonly Switch TurretLane = Add("CombatFixes", "turretlane", true, "bot 砲手開砲當下查射線");
        /// <summary>
        /// lanerescue (2.22.0.2): a rescue (outside rescue, reinforcement) of someone lying in a lane nothing guards waits and
        /// asks the gunner on the radio; into a guarded player's lane it goes and the rescuer says so.
        /// </summary>
        public static readonly Switch LaneRescue = Add("CombatFixes", "lanerescue", true, "救人避開砲口");
        /// <summary>
        /// muzzlefrom (2.22.6.1 hotfix H5, FIXPLAN-1218): a turret's lane starts where the round leaves (the muzzle, vanilla's
        /// Turret.GetFiringPosition, or the first wall between the pivot and the muzzle), forward of it; behind the muzzle only
        /// within the round's blast, never behind the pivot. The player's guard, the bot's launch check and the bot gunner's gate
        /// (CloseCombat.CrewNearShot) use the one geometry. Off: from the pivot with a lane-wide box behind it (2.22.6).
        /// </summary>
        public static readonly Switch MuzzleFrom = Add("CombatFixes", "muzzlefrom", true, "射線從砲口起算");
        /// <summary>
        /// lanewall (2.22.6.1 H5): a crewmate whose centre is out of its room's rectangle (vanilla keeps the room near a gap)
        /// but has an intact wall of its sub between it and the lane is behind that wall, not out in the water. Off: out of the
        /// rectangle is out (2.22.6).
        /// </summary>
        public static readonly Switch LaneWall = Add("CombatFixes", "lanewall", true, "牆後的人不算在射線上");
        /// <summary>
        /// laneshoo (2.22.6.1 H5): a managed bot that holds a shot is told at once to get out of the lane (one line, 30 s
        /// apart; plans its way again, comes in unless out there for a reason), and a held turret keeps its lane. Off: only the
        /// once-a-second crew check, and a held turret's lane lapses 3 s after its last real shot (2.22.6). The shoo follows
        /// muzzlelanes (the crew's lane handling): with muzzlelanes off no bot is shooed, re-planned or sent home; the lane
        /// still lasts.
        /// </summary>
        public static readonly Switch LaneShoo = Add("CombatFixes", "laneshoo", true, "叫擋砲口的人讓開");
        /// <summary>
        /// combataside (2.22.6.1 H8): an escort in a fight (vanilla's AIObjectiveCombat, where the escort's own Act does not
        /// run) steps out of its charge's line of fire first, as it does while following. Off: only while following (2.22.6).
        /// </summary>
        public static readonly Switch CombatAside = Add("CombatFixes", "combataside", true, "護衛交戰中讓開射線");
    }
}
