// contract 2.22.8 C0 (FIXPLAN-1218 §3.3, package K6 medication order and surgery checks). Frozen after C0: the integrator owns
// this part; K6 reads every switch (the medical.xml rule edits are gated by K6's fix="<attr>" reader attribute). Each is
// Restore (false = the 2.22.7 path), applies at once. 8M-1 (the dose log), 8M-2 (the dose
// checks, self-check only) and 8M-12 (diagnostics) have no switch; 8M-10's speaker rule rides on <CareFixes surgerycall>.
namespace CrewWorkPriorities
{
    /// <summary>&lt;CareFixes&gt; (2.22.8, K6): the medication order and the surgery checks from the 12-18 rounds.</summary>
    internal static partial class Fixes
    {
        /// <summary>
        /// opiateguard (2.22.8 C0, FIXPLAN-1218 §3.3 8M-3; K6; Restore; applies now): No opiate for a patient in
        /// respiratory or cardiac arrest, with hypoxemia 30 or more, or with opiate overdose 10 or more; such opiates also
        /// leave the missing list and the craft targets. Off: blocked only at overdose 25.
        /// </summary>
        public static readonly Switch CareOpiateGuard = Add("CareFixes", "opiateguard", true, "鴉片類藥物禁忌");
        /// <summary>
        /// lifefirst (2.22.8 C0, FIXPLAN-1218 §3.3 8M-4; K6; Restore; applies now): Life-saving treatment comes first not
        /// only in arrest but whenever the vital signs are acute (bleeding control is still allowed); the report lists life
        /// signs before fractures. Off: only in arrest.
        /// </summary>
        public static readonly Switch CareLifeFirst = Add("CareFixes", "lifefirst", true, "危急時先救命");
        /// <summary>
        /// needlerenew (2.22.8 C0, FIXPLAN-1218 §3.3 8M-5; K6; Restore; applies now): With Neurotrauma, a chest needle for
        /// a pneumothorax or a tamponade is put in again about 200 seconds before it wears off (2.22.10.1: 100 was too short to
        /// bring one over the dock). Off: only after it is gone.
        /// </summary>
        public static readonly Switch CareNeedleRenew = Add("CareFixes", "needlerenew", true, "胸針提早換");
        /// <summary>
        /// deusizine (2.22.8 C0, FIXPLAN-1218 §3.3 8M-6; K6; Restore; applies now): Deusizine is wanted for blood loss from
        /// 40 (or with fibrillation or cardiac arrest) and needs medical skill 72. Off: the old rule.
        /// </summary>
        public static readonly Switch CareDeusizine = Add("CareFixes", "deusizine", true, "神效劑只在大失血用");
        /// <summary>
        /// castbandage (2.22.8 C0, FIXPLAN-1218 §3.3 8M-7; K6; Restore; applies now): The step before a cast prefers a
        /// plain bandage over an antibleeding one when bandages are aboard. Off: either kind.
        /// </summary>
        public static readonly Switch CareCastBandage = Add("CareFixes", "castbandage", true, "石膏前先用繃帶");
        /// <summary>
        /// bloodfit (2.22.8 C0, FIXPLAN-1218 §3.3 8M-8; K6; Restore; applies now): Missing-item reasons list only blood
        /// packs that fit the patient's type (unknown type: O- only), and name the threshold when blood is not needed yet.
        /// Off: any blood pack.
        /// </summary>
        public static readonly Switch CareBloodFit = Add("CareFixes", "bloodfit", true, "只列合血型的血袋");
        /// <summary>
        /// missingnow (2.22.8 C0, FIXPLAN-1218 §3.3 8M-9; K6; Restore; applies now): A reason that lists only items aboard
        /// that were already given or are waiting to work is not "missing"; the surgery's own reason is shown instead. Off:
        /// the 2.22.7 reason.
        /// </summary>
        public static readonly Switch CareMissingNow = Add("CareFixes", "missingnow", true, "已給過的不算缺藥");
        /// <summary>
        /// memokey (2.22.8 C0, FIXPLAN-1218 §3.3 8M-11; K6; Restore; applies now): The suitable-treatments memo also keys
        /// on the stock and the rescuer's inventory and is skipped while a dose or a surgery runs; a mismatch names the
        /// changed item first. Off: the 2.22.7 memo.
        /// </summary>
        public static readonly Switch CareMemoKey = Add("CareFixes", "memokey", true, "治療快取更精準");
        /// <summary>
        /// arrestfirst (2.22.8 C0, FIXPLAN-1218 §3.3 8M-13; K6; Restore; applies now): While anyone (player or bot) is in
        /// cardiac arrest, the best medic leaves a gun post to resuscitate, and no crafting that saves no life is handed
        /// out. Off: a gun post may keep the medic.
        /// </summary>
        public static readonly Switch CareArrestFirst = Add("CareFixes", "arrestfirst", true, "有人心跳停止時醫官先救");

        // Hotfix 2.22.10.1 (play 12-21): new keys on <CareFixes>, Features (false runs no CWP code for the behaviour).
        /// <summary>
        /// bringacross (2.22.10.1; Feature; applies now): with our station docked, a remedy for a patient whose life is at stake
        /// that lies only on the other side of the dock is brought over: a runner fetches that very item for the caregiver
        /// (the Help task, also in CPR), a surgeon fetches a tool or suture from there, and life-critical crafting counts a
        /// remedy missing when no errand can reach any copy. Off: 2.22.10 (vanilla's search stays on its side of the dock).
        /// </summary>
        public static readonly Switch CareBringAcross = Add("CareFixes", "bringacross", true, "碼頭另一側的救命藥送過來");
        /// <summary>
        /// wearoff (2.22.10.1; Feature; applies now): a temporary hold that wears off (Neurotrauma's chest needle) has a clock
        /// (Triage.LapseOf): once the needle may be renewed (needlec below 30, Triage.RenewBelow) or after it wore off, the
        /// renewal is a Life task with that clock (and may be brought over the dock), the held sign counts for the surgery need
        /// although the scanner doesn't show it yet, the most urgent operation is named first, and a conscious player is told
        /// the deadline, more often as it nears, also when no operation can be offered. Off: 2.22.10 (no clock; the strongest
        /// surgical need is named every 5 minutes).
        /// </summary>
        public static readonly Switch CareWearOff = Add("CareFixes", "wearoff", true, "暫時處置快失效時算救命、開刀提醒說期限");
        /// <summary>
        /// roundclock (2.22.10.1; Feature; applies now): while every player is down and vanilla's 120 s round clock runs, a
        /// downed player's Treat, Help and Carry tasks take that clock (Life) and the triage line says the round's end.
        /// Off: 2.22.10 (only the death forecast).
        /// </summary>
        public static readonly Switch CareRoundClock = Add("CareFixes", "roundclock", true, "全員倒下時照回合鐘算急");
        /// <summary>
        /// holdround (2.22.10.1; Feature; applies now; needs roundclock and &lt;Triage&gt;): while a bot of ours works on a downed
        /// player who can still be saved, vanilla's round clock is held at 45 s left, at most 300 s a round; the start is said in
        /// the chat once per fall (a fall within 30 s of getting up counts as the same one), the end too (not when he gets up,
        /// leaves or vanilla's clock stops; after an end line any player's next hold says its start again). Off: vanilla ends the
        /// round 120 s after the last player went down.
        /// </summary>
        public static readonly Switch CareHoldRound = Add("CareFixes", "holdround", true, "全員倒下但還在救時延長回合");
    }
}
