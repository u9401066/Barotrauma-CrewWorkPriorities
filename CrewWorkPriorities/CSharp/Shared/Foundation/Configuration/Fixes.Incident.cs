// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §19-§23, §14). Frozen after C0 (integrator); K3 reads enemyvessel/boarding/extract/
// turretfirst and the numbers range/silentafter/boardhands, K4 reads checklist/salvage and salvagehands/salvagetime/
// salvageminprice. <IncidentFixes> in priorities.xml (written by C0 with its note). Off in a cwp_board legacy round.
// 2.22.5 C0 (SPEC-2.22.5 §4.4, §8): waterparty + waterrange (K1), recovery, recoverydoors + recoverydeadline (K2), survey +
// cluehorizon (K4), appended; frozen after C0. Kinds and tabs: Foundation/Configuration/SchemaLayout.cs.
// 2.22.7 C0 (SPEC-2.22.7 §4.4): salvagewrecks (K3), after salvage; frozen after C0.
namespace CrewWorkPriorities
{
    /// <summary>&lt;IncidentFixes&gt; (2.22.2): the enemy-vessel incident and what follows it (boarding, extraction, the firing turret first, the checklist, salvage).</summary>
    internal static partial class Fixes
    {
        /// <summary>enemyvessel (K3, §19): an enemy sub within range is an incident (察覺 → 已派 → 交戰中 → 壓制、未肅清 → 我方穩住 → 已肅清); off: none of the rows below act.</summary>
        public static readonly Switch IncidentEnemyVessel = Add("IncidentFixes", "enemyvessel", true, "敵船事故");
        /// <summary>boarding (K3, §20.1): a player aboard the enemy vessel with able hostiles gets an armed boarding party from the board.</summary>
        public static readonly Switch IncidentBoarding = Add("IncidentFixes", "boarding", true, "登艦支援");
        /// <summary>extract (K3, §20.2): a crew member or player down on the enemy vessel is dragged out (or treated in place under cover).</summary>
        public static readonly Switch IncidentExtract = Add("IncidentFixes", "extract", true, "倒在敵船拖出來");
        /// <summary>turretfirst (K3, §20.4): while the vessel fires, our gunners take its firing turret first.</summary>
        public static readonly Switch IncidentTurretFirst = Add("IncidentFixes", "turretfirst", true, "先打敵船砲塔");
        /// <summary>checklist (K4, §23.1): when the vessel is cleared, the post-battle checklist (seal and pump, treat everyone, reload, armour back).</summary>
        public static readonly Switch IncidentChecklist = Add("IncidentFixes", "checklist", true, "戰後清單");
        /// <summary>salvage (K4, §23.2, default off: the user's switch): weapons, ammunition, medicine, suits and valuables brought back from the cleared enemy vessel.</summary>
        public static readonly Switch IncidentSalvage = Add("IncidentFixes", "salvage", false, "拾回敵船物資");
        /// <summary>
        /// salvagewrecks (2.22.7 C0, SPEC-2.22.7 §3.9; K3; Feature; default off, like salvage): items brought back from wrecks
        /// and ruins the crew has been in, once dead and clear of able hostiles, while our sub stays near (SalvageSites). Never
        /// an outpost, a friendly or neutral sub, a player's body. Off: none.
        /// </summary>
        public static readonly Switch IncidentSalvageWrecks = Add("IncidentFixes", "salvagewrecks", false, "沉船遺跡拾回");
        /// <summary>breach (2.22.4 K3, §3.4): a hull with a known open outer gap is an incident (察覺 → 沒人管/已派 → 處理中 → 控制住 → 恢復 → 結束); off: none.</summary>
        public static readonly Switch IncidentBreach = Add("IncidentFixes", "breach", true, "破洞事故");
        /// <summary>fire (2.22.4 K3, §3.4): a hull with a known fire is an incident (the same states as a breach); off: none.</summary>
        public static readonly Switch IncidentFire = Add("IncidentFixes", "fire", true, "火災事故");
        /// <summary>
        /// waterparty (2.22.5 C0, SPEC-2.22.5 §3.1 W1-W3; K1; Restore): anyone in trouble outside the sub but not on an enemy
        /// vessel (a conscious player, or any crew member down) gets Boarding offers from the board (Boarding.Water), the
        /// outside routes get a hostile term, and Escort.Reinforce's own trigger only runs as a counted shadow. Off: 2.22.4.
        /// </summary>
        public static readonly Switch IncidentWaterParty = Add("IncidentFixes", "waterparty", true, "船外增援經工作板");
        /// <summary>
        /// recovery (2.22.5 C0, §3.2 R1/R2/R6/R8; K2; Feature): every breach, fire and enemy-vessel incident that reached
        /// Contained gets a checklist (收尾); its completion is one line, "回到備戰". Off: no checklists, PostBattle's 2.22.4 line.
        /// </summary>
        public static readonly Switch IncidentRecovery = Add("IncidentFixes", "recovery", true, "事故收尾清單");
        /// <summary>
        /// recoverydoors (2.22.5 C0, §3.3 R3; K2; Feature): in recovery, a door the crew shut for water or fire is opened again
        /// by a board job once both sides are dry, no fire, nothing wants it shut and no player touched it since. Off: door
        /// items Waived "開關關閉".
        /// </summary>
        public static readonly Switch IncidentRecoveryDoors = Add("IncidentFixes", "recoverydoors", true, "收尾重開門");
        /// <summary>
        /// survey (2.22.5 C0, §3.4 R4; K4; Restore): clues go through the clue machine and a board job (Investigation.Publish),
        /// kept cluehorizon seconds; after an incident the upkeep round visits the hit rooms first. Off: 2.22.4 (own pick, 120 s).
        /// </summary>
        public static readonly Switch IncidentSurvey = Add("IncidentFixes", "survey", true, "線索查看經工作板");
        /// <summary>
        /// boardwater (2.22.6.1 hotfix H6, FIXPLAN-1218): a player in the water at an enemy vessel keeps its boarding cover
        /// whatever is in his hands, and the water cover's stay-inside rule honours the boarding exception (the vessel
        /// Contained or later, StayInside.BoardSortieMayGo): no block, no recall. Off: unarmed in the water is a water cover,
        /// blocked and recalled while the stay window is open (2.22.6).
        /// </summary>
        public static readonly Switch BoardWater = Add("IncidentFixes", "boardwater", true, "敵船旁水中掩護照登艦例外");
        /// <summary>
        /// ownsortie (2.22.6.1 H7): a Boarding or Extract lease whose own grant started the bot's sortie (Escort.SendGuard) is
        /// parked as a player's order only for a player's own order (Escort.HasPlayerOrders), and a helm lease taken by a Life
        /// job is a forced hand-over. Off: the board's own sortie counts as an order (2.22.6).
        /// </summary>
        public static readonly Switch OwnSortie = Add("IncidentFixes", "ownsortie", true, "工作板派的掩護不算玩家命令");
        /// <summary>range (K3): metres from our sub within which an enemy vessel is an incident.</summary>
        public static readonly Number IncidentRange = AddNumber("IncidentFixes", "range", 200f, 50f, 1000f);
        /// <summary>silentafter (K3): seconds after its last launch a turret no longer counts as able to fire (when nobody operates it).</summary>
        public static readonly Number SilentAfter = AddNumber("IncidentFixes", "silentafter", 45f, 10f, 300f);
        /// <summary>boardhands (K3): bots in a boarding party.</summary>
        public static readonly Number BoardHands = AddNumber("IncidentFixes", "boardhands", 2f, 1f, 4f);
        /// <summary>salvagehands (K4): bots salvaging at the same time.</summary>
        public static readonly Number SalvageHands = AddNumber("IncidentFixes", "salvagehands", 2f, 1f, 6f);
        /// <summary>salvagetime (K4): seconds of salvage in all, after the vessel is cleared.</summary>
        public static readonly Number SalvageTime = AddNumber("IncidentFixes", "salvagetime", 600f, 60f, 3600f);
        /// <summary>salvageminprice (K4): the vanilla price from which an item of no other salvaged role counts as valuable.</summary>
        public static readonly Number SalvageMinPrice = AddNumber("IncidentFixes", "salvageminprice", 200f, 0f, 100000f);
        /// <summary>waterrange (2.22.5, with waterparty; K1): metres around a water charge within which a threat counts and armed crew are fighters.</summary>
        public static readonly Number WaterRange = AddNumber("IncidentFixes", "waterrange", 30f, 10f, 100f);
        /// <summary>recoverydeadline (2.22.5, with recovery; K2): seconds a checklist may run before it is Overdue (then 600 s of grace).</summary>
        public static readonly Number RecoveryDeadline = AddNumber("IncidentFixes", "recoverydeadline", 600f, 120f, 3600f);
        /// <summary>cluehorizon (2.22.5, with survey; K4): seconds a clue is kept unseen or offered before it expires.</summary>
        public static readonly Number ClueHorizon = AddNumber("IncidentFixes", "cluehorizon", 600f, 120f, 1800f);
    }
}
