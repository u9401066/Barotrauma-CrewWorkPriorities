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

        // 2.22.6 C0 (SPEC-2.22.6 §4.4, §8): new keys on <CareFixes>, frozen after C0. Off: 2.22.5. All off in a legacy round.
        /// <summary>
        /// careplan (2.22.6, K1; Restore): one care plan per patient (the next step, one block reason with its source), the
        /// deferred definitive treatment as a plan step, and the casualty incident. Off: the old per-gate texts, no incident.
        /// </summary>
        public static readonly Switch CareCarePlan = Add("CareFixes", "careplan", true, "一個病人一張計畫");
        /// <summary>explicitstakes (2.22.6, K1; Restore): Treat, Carry and SeekCare state their stake (S = 1 for every life, q and clock from Triage). Off: Stakes.Default.</summary>
        public static readonly Switch CareExplicitStakes = Add("CareFixes", "explicitstakes", true, "醫療明訂人命");
        /// <summary>
        /// rescueboard (2.22.6, K1-K4; Restore): Treat, Carry and SeekCare are board-solved, and BuddyAid, the ward round, the
        /// blood jobs, Teamwork and medical crafting are board jobs; the medical back-offs go through FailMemory. Off: the
        /// caregiver order, the features' own picks and the private back-off tables (2.22.5).
        /// </summary>
        public static readonly Switch CareRescueBoard = Add("CareFixes", "rescueboard", true, "救治交給工作板");
        /// <summary>outsideretry (2.22.6, K3; Restore): the outside rescue's run machine (wait for cover, another exit, a give-up always said). Off: 2.22.5's wait, give up, 30 s, the same way again. Off by default in 2.22.6 (trial: review rounds 6-10 kept finding edge cases in the run machine) and still off in 2.22.7: the 2.22.7 review found one more important case (rescue-1, a guard knocked down under the cover) and two minor ones, fixed without a clean review round after them (decision G12); 2.22.8 decides again.</summary>
        public static readonly Switch CareOutsideRetry = Add("CareFixes", "outsideretry", false, "出艙救援換路");
        /// <summary>evaccarry (2.22.6, K4; Restore): an evacuating bot dragging a casualty keeps it when it can still get out, timed at drag speed. Off: the casualty is released (2.22.3).</summary>
        public static readonly Switch CareEvacCarry = Add("CareFixes", "evaccarry", true, "撤離帶著傷患");
        /// <summary>craftincrisis (2.22.6, K4; Feature, D4): in a crisis one craft job for the one missing remedy that blocks a life step. Off: no crafting in a crisis.</summary>
        public static readonly Switch CareCraftInCrisis = Add("CareFixes", "craftincrisis", true, "急救中做缺的藥");
        /// <summary>coverwait (2.22.6, with outsideretry; K3): seconds an outside rescue waits for cover before it gives up with the reason.</summary>
        public static readonly Number CoverWait = AddNumber("CareFixes", "coverwait", 60f, 30f, 180f);

        // Hotfix 2.22.6.1 (FIXPLAN-1218 §1): new keys on <CareFixes>. Off: 2.22.6. All off in a legacy round.
        /// <summary>
        /// playergates (H1): a player &lt;Surgery players&gt; lets the crew operate on (lying on a bed or table, or down at
        /// home) passes the operating pass's own gates (Candidate, NotOperable, the awake wait), and a downed player is
        /// operated on where he lies (never moved). The reason a player is not operated on goes to the console. Off: 2.22.6
        /// (every player stopped before the patient gate: only the radio hint).
        /// </summary>
        public static readonly Switch SurgeryPlayerGates = Add("CareFixes", "playergates", true, "玩家開刀過關");
        /// <summary>
        /// surgerycall (H1, 8M-10): the radio line "lie on the bed, I'll operate" is not said in combat, to a player at 0 %
        /// life, or when no surgeon of ours could operate on him now. Off: 2.22.6.
        /// </summary>
        public static readonly Switch SurgeryCallTiming = Add("CareFixes", "surgerycall", true, "開刀提醒看時機");
        /// <summary>
        /// prepsafe (H2): the operating table's prep takes only its own place's things (never a player-placed one or one a
        /// player holds back), only into a shelf a bot can open, cools a failed item and shelf down for 10 minutes, and a
        /// failed trip keeps the item in the pocket for tidying instead of dropping it. Off: 2.22.6.
        /// </summary>
        public static readonly Switch TablePrepSafe = Add("CareFixes", "prepsafe", true, "手術台整備守本分");
        /// <summary>
        /// coldstore (H9): what must be kept cold (its own XML decays outside a "refrigerated" container: Neurotrauma's gel
        /// packs, organs, limbs) is put away only into a refrigerated container (Neurotrauma's carried one too), else kept
        /// on the bot; one line for such a thing decaying in a cabinet nobody may move it out of. Off: 2.22.6.
        /// </summary>
        public static readonly Switch ColdStore = Add("CareFixes", "coldstore", true, "冷藏品進冷藏");
    }
}
