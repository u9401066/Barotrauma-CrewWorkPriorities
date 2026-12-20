// contract 2.21.1 (base commit). Owner after fan-out: Q4 medical. <CareFixes> in priorities.xml (written by the base).
namespace CrewWorkPriorities
{
    /// <summary>&lt;CareFixes&gt;: the 2.21.3 fixes of care (penalties only for no-shows, surgery and lending through the roster, the bed's range).</summary>
    internal static partial class Fixes
    {

        // 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §20.3, §21, §14): new keys on <CareFixes>, read by K1 (frozen after C0).

        // 2.22.6 C0 (SPEC-2.22.6 §4.4, §8): new keys on <CareFixes>, frozen after C0. Off: 2.22.5.
        /// <summary>outsideretry (2.22.6, K3; Restore): the outside rescue's run machine (wait for cover, another exit, a give-up always said). Off: 2.22.5's wait, give up, 30 s, the same way again. Off by default in 2.22.6 (trial: review rounds 6-10 kept finding edge cases in the run machine). On by default from 2.22.7 (decision G15): the 2.22.7 settle fixed the 3 outside-rescue issues its review found (rescue-1 important, rescue-2/3 minor; G12) and recheck rounds 2-5 found none.</summary>
        public static readonly Switch CareOutsideRetry = Add("CareFixes", "outsideretry", true, "出艙救援換路");
        /// <summary>craftincrisis (2.22.6, K4; Feature, D4): in a crisis one craft job for the one missing remedy that blocks a life step. Off: no crafting in a crisis.</summary>
        public static readonly Switch CareCraftInCrisis = Add("CareFixes", "craftincrisis", true, "急救中做缺的藥");
        /// <summary>coverwait (2.22.6, with outsideretry; K3): seconds an outside rescue waits for cover before it gives up with the reason.</summary>
        public static readonly Number CoverWait = AddNumber("CareFixes", "coverwait", 60f, 30f, 180f);

        // Hotfix 2.22.6.1 (FIXPLAN-1218 §1): new keys on <CareFixes>. Off: 2.22.6.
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
