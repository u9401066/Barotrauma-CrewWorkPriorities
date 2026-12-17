// contract 2.21.1 (base commit). Owner after fan-out: Q4 medical. <CareFixes> in priorities.xml (written by the base).
namespace CrewWorkPriorities
{
    /// <summary>&lt;CareFixes&gt;: the 2.21.3 fixes of care (penalties only for no-shows, surgery and lending through the roster, the bed's range).</summary>
    internal static partial class Fixes
    {
        /// <summary>treatbackoff (T): the 20 s "took it and didn't come" back-off only when the holder really didn't come (not a reflex, an order or a preemption).</summary>
        public static readonly Switch TreatBackoff = Add("CareFixes", "treatbackoff", true, "救治只罰沒到");
        /// <summary>errandlapse (T): an errand's owner timeout runs only when the holder didn't come or got stuck; medical crafting called away keeps its 180 s.</summary>
        public static readonly Switch ErrandLapse = Add("CareFixes", "errandlapse", true, "差事被叫走不算逾時");
        /// <summary>surgeryroster (7a): surgery picks its surgeon through the roster (a tethered warden goes only by the life floor, and says it hands the reactor over).</summary>
        public static readonly Switch SurgeryRoster = Add("CareFixes", "surgeryroster", true, "手術走名冊");
        /// <summary>lendroster (7b): lending a tool or weapon picks the lender through the roster.</summary>
        public static readonly Switch LendRoster = Add("CareFixes", "lendroster", true, "借東西走名冊");
        /// <summary>huskroster (7b): the husk cure's giver is picked through the roster.</summary>
        public static readonly Switch HuskRoster = Add("CareFixes", "huskroster", true, "畫皮解藥走名冊");
        /// <summary>bedrange (C-09): a patient drifting out of the bed's range for a moment doesn't abort the surgery (a grace and a pull back).</summary>
        public static readonly Switch BedRange = Add("CareFixes", "bedrange", true, "病床範圍寬限");
        /// <summary>
        /// dragpath: the drag route of a downed patient with no carrier yet (the stretcher) is searched with a crewmate's path
        /// finder that can climb, not the patient's own (vanilla refuses every ladder up to someone who can't interact).
        /// </summary>
        public static readonly Switch DragPath = Add("CareFixes", "dragpath", true, "擔架用能爬梯的人找路");

        // 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §20.3, §21, §14): new keys on <CareFixes>, read by K1 (frozen after C0).
        /// <summary>selfloan (K1, §21.3): a bot treating itself asks a crewmate for a dose in their pockets, as a caregiver does (not while fighting).</summary>
        public static readonly Switch SelfLoan = Add("CareFixes", "selfloan", true, "自己治療也借藥");
        /// <summary>effectcheck (K1, §21.4): a declared remedy is chosen only if its effects really lower the affliction (on the patient, or on the user when that is the patient).</summary>
        public static readonly Switch EffectCheck = Add("CareFixes", "effectcheck", true, "選藥先驗效果");
        /// <summary>missingwhy (K1, §21.2): "nothing usable" says why per remedy (none aboard, kept for the critical, watched, in a pocket, locked, unsafe, ...).</summary>
        public static readonly Switch MissingWhy = Add("CareFixes", "missingwhy", true, "缺藥說原因");
        /// <summary>nobedcall (K1, §20.3): instructions to a player ("lie on the bed") only to a player at home or our station, with no hostile in the room and not just hit.</summary>
        public static readonly Switch NoBedCall = Add("CareFixes", "nobedcall", true, "不合時宜的話不說");
        /// <summary>postbattlecare (K1, §21.6): after a battle (the vessel steadied or cleared) everyone's watched small wounds are treated once.</summary>
        public static readonly Switch PostBattleCare = Add("CareFixes", "postbattlecare", true, "戰後治小傷");
    }
}
