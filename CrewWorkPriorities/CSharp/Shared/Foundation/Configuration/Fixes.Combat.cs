// 2.21.3 R1 (fire coordination when crewmates fight hand to hand). <CombatFixes> in priorities.xml (the element, its
// notes and the Sections/Register/AreaWords entries in Fixes.cs are the integrator's). Read as Fixes.X.On / Fixes.X.Value.
namespace CrewWorkPriorities
{
    /// <summary>
    /// &lt;CombatFixes&gt;: fire coordination when crewmates fight hand to hand (2.21.3 A). Every switch "false" (or a
    /// cwp_board legacy round) is 2.21.2's close combat: the zero-tolerance hold and nothing else.
    /// </summary>
    internal static partial class Fixes
    {
        /// <summary>meleeassist: a shooter held by a tangle, carrying a melee weapon, on the far side and close, helps hand to hand.</summary>
        public static readonly Switch MeleeAssist = Add("CombatFixes", "meleeassist", true, "換近戰幫忙");
        /// <summary>assistrange: how close (px) the enemy must be for a melee assist (100-800).</summary>
        public static readonly Number AssistRange = AddNumber("CombatFixes", "assistrange", 400f, 100f, 800f);
        /// <summary>meleestick: an assist lasts at least this long (s, 2-20) unless the enemy is gone or the helper badly hurt.</summary>
        public static readonly Number MeleeStick = AddNumber("CombatFixes", "meleestick", 6f, 2f, 20f);
        /// <summary>standaside: non-combat roles don't go hand to hand with an armed boarder while someone shoots at it; tangled ones step out.</summary>
        public static readonly Switch StandAside = Add("CombatFixes", "standaside", true, "非戰鬥職務退開");
        /// <summary>standasideall (default off): step aside from every enemy, not only armed ones and husks.</summary>
        public static readonly Switch StandAsideAll = Add("CombatFixes", "standasideall", false, "對所有敵人都退開");
        /// <summary>callback: a shooter tells a tangled crewmate who is hurt or losing to fall back.</summary>
        public static readonly Switch Callback = Add("CombatFixes", "callback", true, "叫受傷的隊友退開");
        /// <summary>callbackhurt: a tangled crewmate below this share of its vitality is called back (0.1-0.9).</summary>
        public static readonly Number CallbackHurt = AddNumber("CombatFixes", "callbackhurt", 0.5f, 0.1f, 0.9f);
        /// <summary>standoff: a shooter held by a tangle stops walking in and keeps <see cref="StandoffRange"/> away.</summary>
        public static readonly Switch Standoff = Add("CombatFixes", "standoff", true, "停火時守距");
        /// <summary>standoffrange: the distance a held shooter keeps from the tangle (px, 100-800).</summary>
        public static readonly Number StandoffRange = AddNumber("CombatFixes", "standoffrange", 350f, 100f, 800f);
        /// <summary>backoff: a held shooter already too close to the tangle backs off when there is room.</summary>
        public static readonly Switch BackOff = Add("CombatFixes", "backoff", true, "太近就後退");
        /// <summary>flank: shooters piled into one doorway go round to another (never opposite, never a ladder).</summary>
        public static readonly Switch Flank = Add("CombatFixes", "flank", true, "從別的門打");
        /// <summary>flanktime: the longest walk to a flank post (s, 4-30).</summary>
        public static readonly Number FlankTime = AddNumber("CombatFixes", "flanktime", 12f, 4f, 30f);
        /// <summary>retarget: a shooter held by the shooter cap takes another intruder nobody shoots at (only the order changes).</summary>
        public static readonly Switch Retarget = Add("CombatFixes", "retarget", true, "射手滿了改打別隻");
        /// <summary>holdsee: a shot vanilla itself holds (a crewmate on its ray) counts as a hold, so the rules above see it.</summary>
        public static readonly Switch HoldSee = Add("CombatFixes", "holdsee", true, "原版擋槍也算停火");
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
    }
}
