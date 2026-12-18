// contract 2.22.0 (base commit). Owner after fan-out: P4 behaviour. <ShipFixes> in priorities.xml (written by the base, with
// its note; P4 owns the element and its note). cwp_board legacy turns every switch off for the round (Fixes.LegacyRound).
namespace CrewWorkPriorities
{
    /// <summary>&lt;ShipFixes&gt;: the 2.22.0 sinking and air behaviour (A1 ballast while sinking, A2 the ascend, A4 air and pressure on the sub alert).</summary>
    internal static partial class Fixes
    {
        /// <summary>ballastsinking (A1): already too heavy and sinking, ballast breaches count as a buoyancy risk and are sealed, not deferred.</summary>
        public static readonly Switch BallastSinking = Add("ShipFixes", "ballastsinking", true, "已過重下沉時壓載照補");
        /// <summary>ascend (A2, decision D2): nobody human at the helm, too heavy and sinking, and the crush clock under ascendat or the dry zone flooded past ascendflood: the autopilot takes the sub up; a player at the helm takes it back at once.</summary>
        public static readonly Switch Ascend = Add("ShipFixes", "ascend", true, "沒人掌舵時往上浮");
        /// <summary>ascendat: the crush clock (seconds) under which the ascend starts.</summary>
        public static readonly Number AscendAt = AddNumber("ShipFixes", "ascendat", 600f, 60f, 3600f);
        /// <summary>ascendflood: the share of the dry rooms' volume under water above which the ascend starts (0.5: more than half).</summary>
        public static readonly Number AscendFlood = AddNumber("ShipFixes", "ascendflood", 0.5f, 0.1f, 1f);
        /// <summary>airalert (A4): the sub alert also tells of a room's air running out and of lethal pressure coming, for rooms the crew knows of (I3).</summary>
        public static readonly Switch AirAlert = Add("ShipFixes", "airalert", true, "空氣和水壓上船況通報");
        /// <summary>airneed (A4): an oxygen generator without power or broken while an air clock runs is a Life need (taken by the dispatch's air duty).</summary>
        public static readonly Switch AirNeed = Add("ShipFixes", "airneed", true, "製氧機的空氣需求");
        /// <summary>
        /// playersuit (2.22.0.1): a conscious player of ours at home with no diving suit worn or carried, in a room that turns
        /// deadly within playersuitahead seconds (or already is), gets one brought (with a tank) before running out of breath.
        /// Off: only once out of breath in a deadly room (2.22.0's buddy aid).
        /// </summary>
        public static readonly Switch PlayerSuit = Add("ShipFixes", "playersuit", true, "幫玩家送潛水衣");
        /// <summary>playersuitahead: seconds before the player's room turns deadly that the suit is sent for (30-600).</summary>
        public static readonly Number PlayerSuitAhead = AddNumber("ShipFixes", "playersuitahead", 120f, 30f, 600f);
        /// <summary>
        /// outsideedge (2.22.0.2): a path edge outside the hull where a bot gave up after being stuck (16 s) is avoided by
        /// every managed bot's path for edgememory seconds, so the next way in (or the drag home) goes round another way.
        /// </summary>
        public static readonly Switch OutsideEdge = Add("ShipFixes", "outsideedge", true, "船外卡點換路");
        /// <summary>edgememory: seconds (60-1800) such an edge is avoided.</summary>
        public static readonly Number EdgeMemory = AddNumber("ShipFixes", "edgememory", 300f, 60f, 1800f);
        /// <summary>
        /// evacuate (2.22.3 C0, SPEC §3.8; K3): an unprotected bot leaves a room before the crew-known ETA to lethal pressure
        /// (ETA &lt; walk-out + evacmargin), as a Life stake on the pinned SuitUp offer. Off: 2.22.2's suit run (danger under 60 s).
        /// Runs inside the suit run (SPEC §3.8): with &lt;SuitRun enabled="false"&gt; nobody leaves early (recheck r5b-1: said in F3).
        /// </summary>
        public static readonly Switch Evacuate = Add("ShipFixes", "evacuate", true, "致命水壓前先撤離");
        /// <summary>evacmargin: seconds (5-60) added to the walk-out time at which evacuation starts (APPROX A16).</summary>
        public static readonly Number EvacMargin = AddNumber("ShipFixes", "evacmargin", 15f, 5f, 60f);
        /// <summary>
        /// pressuredoors (2.22.3 C0, SPEC §3.9; K3): a flooding compartment empty of unprotected people has its boundary doors
        /// to dry rooms closed by board jobs (Ship layer); a player there or at the door: never closed, a bot only shouts (D3).
        /// The doorhorizon seeds read the suit run's forecast: with &lt;SuitRun enabled="false"&gt; only rooms known full and under
        /// pressure seed (recheck r5b-1: said in F3).
        /// </summary>
        public static readonly Switch PressureDoors = Add("ShipFixes", "pressuredoors", true, "淨空後關門保乾");
        /// <summary>doorhorizon: seconds (30-600) within which a room must turn lethal to count as part of a compartment.</summary>
        public static readonly Number DoorHorizon = AddNumber("ShipFixes", "doorhorizon", 120f, 30f, 600f);
        /// <summary>starvedwhy (2.22.3 C0, SPEC §3.10; K4): one cause for every important load that is on but under-volted (diagnosis only).</summary>
        public static readonly Switch StarvedWhy = Add("ShipFixes", "starvedwhy", true, "缺電原因診斷");
        /// <summary>brokenlink: condition (0-50) at or below which a junction box, relay or battery counts as broken.</summary>
        public static readonly Number BrokenLink = AddNumber("ShipFixes", "brokenlink", 0f, 0f, 50f);
        /// <summary>
        /// suitdeadline (2.22.5 C0, SPEC-2.22.5 §3.5 R5; K4; Restore): every suit a bot donned during an incident is stowed
        /// within suitminutes after the ship is quiet; past the deadline the retry ladder is capped at 30 s and the nearest
        /// container with room is accepted. Off: 2.22.4 (30 s × 2^n, the home locker only).
        /// </summary>
        public static readonly Switch ShipSuitDeadline = Add("ShipFixes", "suitdeadline", true, "潛水衣收好期限");
        /// <summary>suitminutes (2.22.5, with suitdeadline; K4): minutes after the ship is quiet by which the incident's suits are stowed.</summary>
        public static readonly Number SuitMinutes = AddNumber("ShipFixes", "suitminutes", 5f, 1f, 30f);
        /// <summary>
        /// readydevices (2.22.5 C0, §3.6 R7; K4; Feature): the departure check lists engines, ballast pumps and sonar below the
        /// overhaul threshold (report only). Off: not listed.
        /// </summary>
        public static readonly Switch ShipReadyDevices = Add("ShipFixes", "readydevices", true, "出港列出低狀況裝置");
        /// <summary>
        /// powerfeed (2.22.8 C0, SPEC-2.22.8 §3.8; K3; Feature; applies now): When an important device has no power: a
        /// broken link gets a repair job, an open relay is asked about (never switched), reactor problems go to the
        /// reactor's owner, and batteries below their target are charged when the reactor has power to spare. Needs the
        /// power shortage diagnosis. Off: diagnosis only.
        /// </summary>
        public static readonly Switch ShipPowerFeed = Add("ShipFixes", "powerfeed", true, "缺電有人處理");
    }
}
