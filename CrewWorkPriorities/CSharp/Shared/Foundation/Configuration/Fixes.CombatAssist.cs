// contract 2.22.8 C0 (FIXPLAN-1218 §3.2, package K5 combat assistance). Frozen after C0: the integrator owns this part; K5 reads
// every switch. Each is Restore (false = the 2.22.7 path), applies at once, off in a cwp_board legacy round. 8C-1's remainder
// rides on <CombatFixes lanewall>; 8C-3's wording, 8C-9 and 8C-10 (log text only) have no switch.
namespace CrewWorkPriorities
{
    /// <summary>&lt;CombatFixes&gt; and &lt;IncidentFixes&gt; (2.22.8, K5): combat assistance from the 12-18 rounds.</summary>
    internal static partial class Fixes
    {
        /// <summary>
        /// armedwindow (2.22.8 C0, FIXPLAN-1218 §3.2 8C-4; K5; Restore; applies now): Once an enemy craft's incident is
        /// contained, its turrets alone no longer keep the stay-inside window shut; it shuts again at once when the craft
        /// re-engages, a turret is manned or it fires. Off: any working turret keeps it shut.
        /// </summary>
        public static readonly Switch CombatArmedWindow = Add("CombatFixes", "armedwindow", true, "敵船穩住後不擋出艙");
        /// <summary>
        /// covertenure (2.22.8 C0, FIXPLAN-1218 §3.2 8C-5; K5; Restore; applies now): Boarding cover and extraction keep
        /// their holder for a minimum time while preparing, even in an emergency, and every hand-over of them is logged.
        /// Off: the 2.22.7 tenure.
        /// </summary>
        public static readonly Switch IncidentCoverTenure = Add("IncidentFixes", "covertenure", true, "掩護不頻繁換人");
        /// <summary>
        /// escortgap (2.22.8 C0, FIXPLAN-1218 §3.2 8C-6; K5; Restore; applies now): An escort in the water near a player
        /// inside a room swims to that room's nearest opening to the sea and goes in. Off: the escort only follows paths.
        /// </summary>
        public static readonly Switch CombatEscortGap = Add("CombatFixes", "escortgap", true, "護衛從破洞進房");
        /// <summary>
        /// escortammo (2.22.8 C0, FIXPLAN-1218 §3.2 8C-7; K5; Restore; applies now): In combat an escort whose gun lacks
        /// ammo drops its least useful clutter on its own sub's floor to take an ammo stack. Off: no room, no ammo.
        /// </summary>
        public static readonly Switch CombatEscortAmmo = Add("CombatFixes", "escortammo", true, "護衛丟雜物換彈藥");
        /// <summary>
        /// gunnergrace (2.22.8 C0, FIXPLAN-1218 §3.2 8C-8; K5; Restore; applies now): Once chosen, the second gunner is not
        /// re-picked within a grace time unless downed or ordered. Off: it may change at every solve.
        /// </summary>
        public static readonly Switch CombatGunnerGrace = Add("CombatFixes", "gunnergrace", true, "第二砲手不亂換");
        /// <summary>
        /// stableline (2.22.8 C0, FIXPLAN-1218 §3.2 8C-11; K5; Restore; applies now): The sub alert does not say the ship
        /// is stable while a player is critical or down; it says the ship is holding and help is on the way. Off: the
        /// 2.22.7 line.
        /// </summary>
        public static readonly Switch CombatStableLine = Add("CombatFixes", "stableline", true, "玩家倒下時不說穩住");
        /// <summary>
        /// armoryammo (2.22.8 C0, FIXPLAN-1218 §3.2 8C-12; K5; Restore; applies now): For a sortie the work board sent, the
        /// armory only tops up ammo and does not fetch a weapon. Off: the 2.22.7 armory run.
        /// </summary>
        public static readonly Switch CombatArmoryAmmo = Add("CombatFixes", "armoryammo", true, "出艙護衛只補彈藥");
    }
}
