// 2.21.3 (R2, combat loadout). <GearFixes> in priorities.xml: combatgear ... brokenat (rating and firstpick are R3's, in
// Fixes.Rating.cs). The element is read once Fixes.Sections and Fixes.Register list "GearFixes" (P0, the integrator).
namespace CrewWorkPriorities
{
    /// <summary>&lt;GearFixes&gt; (2.21.3, feature B): putting on armour before a boarding reaches the fighters, and changing back after it.</summary>
    internal static partial class Fixes
    {
        /// <summary>combatgear: when boarded (or a hostile crew's craft closes in) the fighters (security; with none, the fallback by &lt;Arm rank&gt;) put on the best armour and helmet nearby, only when they get there before contact and aren't fighting yet; medics and fixers stay light. Off: no combat swap (2.21.2); records already made still change back.</summary>
        public static readonly Switch GearCombat = Add("GearFixes", "combatgear", true, "戰備換裝");
        /// <summary>approach: a hostile crew's craft closing within approachwindow seconds starts the swap before anyone is aboard (T2).</summary>
        public static readonly Switch GearApproach = Add("GearFixes", "approach", true, "敵船接近先換裝");
        /// <summary>approachwindow: seconds ahead a closing hostile craft counts (T2).</summary>
        public static readonly Number GearApproachWindow = AddNumber("GearFixes", "approachwindow", 120f, 30f, 300f);
        /// <summary>alarm: the battle alarm with a monster lead also has security suit up (T3; default off: most monsters never board, armour slows the gunners).</summary>
        public static readonly Switch GearAlarm = Add("GearFixes", "alarm", false, "怪物警報換裝");
        /// <summary>margin: seconds the swap must be done before contact.</summary>
        public static readonly Number GearMargin = AddNumber("GearFixes", "margin", 8f, 0f, 30f);
        /// <summary>maxtrip: the longest walk (seconds) to armour.</summary>
        public static readonly Number GearMaxTrip = AddNumber("GearFixes", "maxtrip", 40f, 10f, 120f);
        /// <summary>gainmin: the least combat score gain worth a trip.</summary>
        public static readonly Number GearGainMin = AddNumber("GearFixes", "gainmin", 8f, 1f, 50f);
        /// <summary>combatslow: the most indoor slowdown security accepts in a fight (a fallback fighter two thirds of it).</summary>
        public static readonly Number GearCombatSlow = AddNumber("GearFixes", "combatslow", 0.45f, 0f, 1f);
        /// <summary>priority: the trip's priority (above the fight loop 59, the guns 59.2 and cover 59.3; below the recall 59.7, the life-saver 59.75, diving gear and orders).</summary>
        public static readonly Number GearPriority = AddNumber("GearFixes", "priority", Bands.GearTrip, 40f, 69f);
        /// <summary>restoreafter: quiet seconds after the boarding before changing back (never before the armory's weapon return).</summary>
        public static readonly Number GearRestoreAfter = AddNumber("GearFixes", "restoreafter", 90f, 30f, 600f);
        /// <summary>flapwindow: a fight within this many seconds after a change back makes the next change back wait flapquiet.</summary>
        public static readonly Number GearFlapWindow = AddNumber("GearFixes", "flapwindow", 60f, 0f, 300f);
        /// <summary>flapquiet: the quiet a change back waits for after a flap.</summary>
        public static readonly Number GearFlapQuiet = AddNumber("GearFixes", "flapquiet", 240f, 60f, 1200f);
        /// <summary>brokenat: armour at or below this condition percent is never put on.</summary>
        public static readonly Number GearBrokenAt = AddNumber("GearFixes", "brokenat", 5f, 0f, 50f);
    }
}
