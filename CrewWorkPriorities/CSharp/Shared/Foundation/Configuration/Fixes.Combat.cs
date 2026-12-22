// 2.21.3 R1 (fire coordination when crewmates fight hand to hand). <CombatFixes> in priorities.xml (the element, its
// notes and the Sections/Register/AreaWords entries in Fixes.cs are the integrator's). Read as Fixes.X.On / Fixes.X.Value.
// 2.22.2 K3: M1 removed the coordination's moves; their keys are retired (RetiredCombat, since 2.22.9 in Fixes.Retired.cs).
namespace CrewWorkPriorities
{
    /// <summary>
    /// &lt;CombatFixes&gt;: fire coordination when crewmates fight hand to hand (2.21.3 A: since 2.22.2 only the stand-aside
    /// latch) and the 2.22.0.1/2.22.0.2 hotfixes. Every switch "false" is 2.21.2's close
    /// combat: the zero-tolerance hold and nothing else.
    /// </summary>
    internal static partial class Fixes
    {
        /// <summary>standasideall (default off): step aside from every enemy, not only armed ones and husks.</summary>
        public static readonly Switch StandAsideAll = Add("CombatFixes", "standasideall", false, "對所有敵人都退開");
        /// <summary>
        /// fightback (2.25.2, Feature): under fire (an enemy vessel shooting, monsters breaking the hull) the hands are split between
        /// the guns and the leaks by a forecast (Domain/Ship/FightRepair): a gun that reaches the attacker stays manned and fed unless
        /// leaving it saves the ship, gunners aren't called to other work, welders take the holes that matter first, and the
        /// players are told the way out when the ship would go first. Off: the shares of &lt;Gunnery repairshare crisisshare&gt;.
        /// </summary>
        public static readonly Switch FightBack = Add("CombatFixes", "fightback", true, "邊打邊修");
        /// <summary>stayrange: an armed hostile craft whose hull is this close to ours (m, 10-300) holds the crew inside.</summary>
        public static readonly Number StayRange = AddNumber("CombatFixes", "stayrange", 80f, 10f, 300f);
        /// <summary>stayhold: seconds the hold lasts after the last sign of the craft (in range, or a hit on one of us from it).</summary>
        public static readonly Number StayHold = AddNumber("CombatFixes", "stayhold", 30f, 5f, 300f);
        /// <summary>lanerange: how far (m, 20-500) a lane counts for the crew's paths and calls (the shot guard checks the round's whole flight).</summary>
        public static readonly Number LaneRange = AddNumber("CombatFixes", "lanerange", 100f, 20f, 500f);
        /// <summary>lanewidth: a lane's half-width at the turret (m, 0.5-5), before the round's collider and blast are added.</summary>
        public static readonly Number LaneWidth = AddNumber("CombatFixes", "lanewidth", 1f, 0.5f, 5f);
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
        /// laneplayers (2.25.1; Feature; applies now): a player's own shot is held while one of ours is in front of the muzzle
        /// (2.20.2, without a switch since 2.22.9). Off: vanilla, his shot goes; a bot's is held all the same.
        /// </summary>
        public static readonly Switch LanePlayers = Add("CombatFixes", "laneplayers", true, "玩家的砲口前有自己人時不發");
        /// <summary>
        /// combataside (2.22.6.1 H8): an escort in a fight (vanilla's AIObjectiveCombat, where the escort's own Act does not
        /// run) steps out of its charge's line of fire first, as it does while following. Off: only while following (2.22.6).
        /// </summary>
        public static readonly Switch CombatAside = Add("CombatFixes", "combataside", true, "護衛交戰中讓開射線");
    }
}
