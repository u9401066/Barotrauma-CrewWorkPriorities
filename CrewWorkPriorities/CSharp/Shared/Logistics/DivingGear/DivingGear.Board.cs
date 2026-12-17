// target: CrewWorkPriorities/CSharp/Shared/Logistics/DivingGear/DivingGear.Board.cs
// contract 2.21.0 (base commit). Owner after fan-out: WP6 stations.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The suit kinds on the work board (2.21.0), both pinned to the wearer: SuitUp before it is urgent (deferred for a
    /// seated gunner or watch whose room has no flood clock, granted when the room's clock gets shorter than the walk and
    /// the suit), and StowSuit as a chore ordered on the same scale (deferred for a gun post or a helm with a player outside).
    /// The urgent suit run stays a reflex.
    /// </summary>
    internal static partial class DivingGear
    {
        /// <summary>
        /// A seated gunner's suit trip waits while its room's flood clock (own breach, its pool, lethal pressure) is longer
        /// than this: the walk to a locker and the suit with a margin (a suit run that turns urgent goes at 96 regardless).
        /// </summary>
        internal const float SuitLead = 90f;
        /// <summary>2.21.1 (G-03): on top of the bot's own route to its planned suit, for putting it on and for the estimate's error.</summary>
        private const float SuitMargin = 20f;
        /// <summary>2.21.1 (G-03): the lead is never shorter than this (a suit in the next room still needs the gunner to get up).</summary>
        private const float MinSuitLead = 30f;
        /// <summary>The mechanism the suit lead's audit lines name.</summary>
        private const string SuitMechanism = "潛水裝";

        /// <summary>
        /// How long before its room turns dangerous a seated gunner goes for its suit. 2.21.1 (G-03, &lt;StationFixes suitlead&gt;):
        /// its own route seconds to the suit the suit run planned for it (<see cref="SuitRun.RouteSeconds"/>) plus
        /// <see cref="SuitMargin"/>, at least <see cref="MinSuitLead"/>; recomputed at every check, so a new breach (a shorter
        /// room clock) or a changed plan is weighed again at once. No plan yet, or the fix off: the fixed <see cref="SuitLead"/>.
        /// </summary>
        internal static float LeadOf(Character c, out float route)
        {
            route = float.NaN;
            if (!Fixes.SuitLead.On) { return SuitLead; }
            route = SuitRun.RouteSeconds(c);
            return float.IsNaN(route) ? SuitLead : Math.Max(MinSuitLead, route + SuitMargin);
        }

        /// <summary>The lead of a seated gunner's suit (<see cref="LeadOf(Character, out float)"/>), for the smoke check.</summary>
        internal static float LeadOf(Character c) => LeadOf(c, out _);

        /// <summary>
        /// 2.21.1 (G-03, suitlead on): the seconds to spare on the way to the planned suit (<see cref="SuitRun.SlackSeconds"/>,
        /// <paramref name="which"/> the room whose clock it is); NaN with the fix off or no suit planned.
        /// </summary>
        internal static float SlackOf(Character c, out string which)
        {
            which = null;
            return Fixes.SuitLead.On ? SuitRun.SlackSeconds(c, out which) : float.NaN;
        }

        /// <summary>For the smoke check: the suit's room or the way to it leaves less than the margin (a deferral must end).</summary>
        internal static bool SlackShort(Character c) => SlackOf(c, out _) is float s && !float.IsNaN(s) && s < SuitMargin;

        /// <summary>The lead in words for the console: "提前 48 秒＝路程 28 秒＋20 秒" or "提前 90 秒（固定）".</summary>
        private static string LeadWords(float lead, float route) =>
            float.IsNaN(route) ? $"提前 {lead:0} 秒（固定{(Fixes.SuitLead.On ? "，還沒有路程估計" : "")}）" : $"提前 {lead:0} 秒＝路程 {route:0} 秒＋{SuitMargin:0} 秒";

        private static bool SuitOn => WorkBoard.IsOn(WorkKind.SuitUp);
        private static bool StowOn => WorkBoard.IsOn(WorkKind.StowSuit);

        /// <summary>The SuitUp kind's spec (pinned).</summary>
        public static KindSpec SuitUpSpec() => new KindSpec(WorkKind.SuitUp) { OnEnd = SuitEnded };

        /// <summary>The StowSuit kind's spec (pinned).</summary>
        public static KindSpec StowSuitSpec() => new KindSpec(WorkKind.StowSuit) { OnEnd = StowEnded };

        /// <summary>How long the gear stays on after it was last needed (2.21.0, SuitUp on: as the wearer's mind holds it; strength 0: 30 s).</summary>
        private static double SuitHold(Character c) => SuitOn ? Minds.Shift(c, MindDial.SuitHold, (float)KeepTime) : KeepTime;

        /// <summary>How long a suit waits after it was last needed before it is stowed (2.21.0, StowSuit on: the wearer's own; strength 0: 30 s).</summary>
        private static double StowDelay(Character c) => StowOn ? Minds.Shift(c, MindDial.StowDelay, (float)KeepTime) : KeepTime;

        /// <summary>
        /// Seconds until the wearer's room is a danger (its own breach, its pool of rooms, lethal pressure); 0 while its own
        /// room's flood trigger holds; +infinity: no flood clock.
        /// </summary>
        internal static float RoomClock(Character c)
        {
            var hull = c?.CurrentHull;
            if (hull == null || OwnFlood(c)) { return 0f; }
            return Math.Min(Math.Min(DamageControl.OwnBreachSeconds(hull), DamageControl.PoolSeconds(hull)), SuitRun.Lethal(hull));
        }

        /// <summary>
        /// The bot sits at a turret for us: at a turret's controls now, holding a Gun or Watch lease that isn't parked. A
        /// lease alone isn't enough: a watch stays "present" while its holder repairs elsewhere in a crisis or with nobody to
        /// stand in, and such a bot must not put off its suit.
        /// </summary>
        internal static bool Seated(Character c)
        {
            if (c == null || !Leases.AtTurret(c)) { return false; }
            try { return Leases.All(c).Any(l => (l.Kind == WorkKind.Gun || l.Kind == WorkKind.Watch) && l.State != LeaseState.Parked); }
            catch (Exception e) { WorkBoard.Strike(WorkKind.SuitUp, e); return false; }
        }

        /// <summary>
        /// The suit trip under way (SuitUp on): on the board, its lease asked for (pinned: always granted) and bound to the
        /// trip; parked while the wearer sits at a turret for us and its room has no flood clock within its suit lead (<see cref="LeadOf(Character, out float)"/>)
        /// (said once), resumed as soon as one comes, the post parks or the suit run turns urgent.
        /// </summary>
        private static void SuitTrip(Character c, DiveState state, double now)
        {
            if (!SuitOn || state.Dive is not AIObjectiveFindDivingGear trip) { return; }
            WorkBoard.Guard(WorkKind.SuitUp, () =>
            {
                float clock = RoomClock(c);
                // 2.22.3 (K3, <ShipFixes evacuate>): an evacuating bot's trip is one life on the clock of its room (SPEC-2.22.3 §3.8).
                bool evac = SuitRun.Evacuating(c);
                var offer = new WorkOffer(new WorkKey(WorkKind.SuitUp, c.ID), state.DiveSuit ? "穿潛水衣" : "戴潛水面罩", "潛水裝", 40f,
                    clock: evac ? SuitRun.Lethal(c.CurrentHull) : clock, siteHull: c.CurrentHull?.ID ?? 0, cls: WorkClass.Support, pinnedTo: c.ID, ttl: 4f,
                    stake: evac ? new Stake(Layer.Life, 1f, 1f, SuitRun.EvacWalkOut(c), 0f) : (Stake?)null);
                Gunnery.Publish(offer);
                // Asked again after the board ended it (a parked lease can expire): the deferral is still said once per trip.
                if (!Gunnery.Live(state.SuitLease)) { state.SuitLease = Gunnery.Ask(WorkKind.SuitUp, c, offer, Own(WorkKind.SuitUp), "自己要穿潛水裝", trip, draft: false, out _); }
                var lease = state.SuitLease;
                if (lease == null) { return; }
                state.SuitCheckedAt = now;
                bool seated = Seated(c);
                float lead = LeadOf(c, out float route);
                // 2.21.1 (G-03): the gunner's own room isn't the only clock: the suit's room or a room on the way turning deadly
                // first would cost it the suit, so it also waits only while the run has its margin to spare (suitlead on).
                float slack = SlackOf(c, out string slackRoom);
                bool slackShort = !float.IsNaN(slack) && slack < SuitMargin;
                // 2.22.3 (K3): a gunner due to evacuate doesn't wait at the gun either (an order of a player still parks the lease: the sweep's).
                bool defer = seated && clock >= lead && !slackShort && !SuitRun.Urgent(c) && !(Fixes.Evacuate.On && SuitRun.EvacDue(c));
                bool parked = lease.State == LeaseState.Parked;
                if (defer && !parked)
                {
                    Leases.Park(lease, "守著砲位，房間沒有進水");
                    if (state.SuitDeferSaid) { return; }
                    state.SuitDeferSaid = true;
                    string where = Storage.HullName(c.CurrentHull);
                    string clockText = float.IsPositiveInfinity(clock) ? "沒有進水的時鐘" : $"{clock:0} 秒後才危險";
                    Log.Line($"[CWP 潛水裝] {c.Name}：先守著砲位，{where}{clockText}（{LeadWords(lead, route)}），等要淹到了再去穿（工作板）", Color.LightBlue);
                    Speech.Say(c, Talk.Chatter, Topic.Diving, Lines.Get("stations.suit.deferred", "我先守著砲位，房間真的要進水再去穿潛水衣。"), "cwpsuitdefer", 120f);
                }
                // Only its own deferral: a park by the sweep (an order, a reflex) is the sweep's to lift.
                else if (!defer && parked && lease.Cause == Leases.ParkCause.Owner)
                {
                    Leases.Resume(lease);
                    if (seated && (clock < lead || slackShort) && !state.SuitLeadSaid)
                    {
                        string ended = clock < lead ? "自己房間" : $"{slackRoom}（只剩 {Math.Max(0f, slack):0} 秒餘裕，要 {SuitMargin:0} 秒）";
                        SayLeadEnded(c, state, clock, lead, route, ended);
                    }
                }
            }, null);
        }

        /// <summary>
        /// The stow trip under way (StowSuit on): on the board, its lease asked for and bound to the trip; parked while the
        /// wearer holds a gun post, or the helm with a player outside (logged once), resumed otherwise. True: deferred now.
        /// </summary>
        private static bool StowTrip(Character c, DiveState state, double now)
        {
            if (!StowOn || state.Stow == null) { return false; }
            bool deferred = false;
            WorkBoard.Guard(WorkKind.StowSuit, () =>
            {
                var offer = new WorkOffer(new WorkKey(WorkKind.StowSuit, c.ID), "收潛水衣", "潛水裝", 3f, siteHull: c.CurrentHull?.ID ?? 0,
                    cls: WorkClass.Chore, pinnedTo: c.ID, ttl: 4f);
                Gunnery.Publish(offer);
                // Asked again after the board ended it (a parked lease can expire): the deferral is still logged once per trip.
                if (!Gunnery.Live(state.StowLease)) { state.StowLease = Gunnery.Ask(WorkKind.StowSuit, c, offer, Own(WorkKind.StowSuit), "自己要收潛水衣", state.Stow, draft: false, out _); }
                var lease = state.StowLease;
                if (lease == null) { return; }
                bool post = Leases.All(c).Any(l => l.Kind == WorkKind.Gun && l.State != LeaseState.Parked);
                bool helm = HelmWatch.PlayerOutside && Leases.All(c).Any(l => l.Kind == WorkKind.Helm && l.State != LeaseState.Parked);
                deferred = post || helm;
                bool parked = lease.State == LeaseState.Parked;
                if (deferred && !parked)
                {
                    Leases.Park(lease, post ? "守著砲位" : "玩家在船外，守著駕駛台");
                    if (state.StowDeferSaid) { return; }
                    state.StowDeferSaid = true;
                    Log.Line($"[CWP 潛水裝] {c.Name}：潛水衣晚點收，{(post ? "先守著砲位" : "玩家在船外，先守著駕駛台")}（工作板）", Color.LightBlue);
                }
                else if (!deferred && parked && lease.Cause == Leases.ParkCause.Owner) { Leases.Resume(lease); }
            }, null);
            return deferred;
        }

        /// <summary>
        /// A seated gunner's room clock fell under its suit lead, or the suit's room or the way to it is running out of time
        /// (<paramref name="ended"/>: which clock ended the deferral), and it leaves the turret for its suit: one line per trip
        /// with the route seconds the lead came from; the room's seconds left go to the round report, and whether the fixed
        /// 90 s would have kept it at the turret (G-03's effect).
        /// </summary>
        private static void SayLeadEnded(Character c, DiveState state, float clock, float lead, float route, string ended)
        {
            state.SuitLeadSaid = true;
            string room = float.IsPositiveInfinity(clock) ? "沒有進水時鐘" : $"{clock:0} 秒後危險";
            Log.Line($"[CWP 潛水裝] {c.Name}：{Storage.HullName(c.CurrentHull)} {room}，{LeadWords(lead, route)}；結束暫緩的是{ended} → 離開砲位去穿（機制：{SuitMechanism} suitlead）", Color.Orange);
            if (ended != "自己房間") { Audit.Count(SuitMechanism, "潛水衣那邊的時鐘先到"); }
            Audit.Sample(SuitMechanism, "砲手去穿時房間剩秒", clock);
            if (Fixes.SuitLead.On && !float.IsNaN(route)) { Audit.Count(SuitMechanism, clock >= SuitLead ? "比固定 90 秒早去" : "固定 90 秒也會去"); }
        }

        /// <summary>A pinned need: the wearer's own (never refused for its claims; the board only orders it).</summary>
        private static FreeNeed Own(WorkKind kind) => new FreeNeed(kind, WorkKinds.DefaultClass(kind), float.NaN, null, FreeFlags.AllowOrdered, FreeClaims.None);

        /// <summary>The suit trip is over (put on, given up, swapped for a mask): its lease ends.</summary>
        private static void EndSuitLease(DiveState state, LeaseEnd end)
        {
            state.SuitDeferSaid = false;
            state.SuitLeadSaid = false;
            Gunnery.Drop(ref state.SuitLease, end, end == LeaseEnd.Done ? "穿好了" : "不去穿了");
        }

        /// <summary>The stow trip is over: its lease ends.</summary>
        private static void EndStowLease(DiveState state, LeaseEnd end)
        {
            state.StowDeferSaid = false;
            Gunnery.Drop(ref state.StowLease, end, end == LeaseEnd.Done ? "收好了" : "不收了");
        }

        /// <summary>The board ended a suit trip's lease (the trip itself stays DivingGear's: only our reference goes).</summary>
        private static void SuitEnded(BoardLease lease, LeaseEnd end, string why)
        {
            if (lease?.Bot != null && states.TryGetValue(lease.Bot, out var state) && state.SuitLease == lease) { state.SuitLease = null; }
        }

        /// <summary>The board ended a stow trip's lease (the same).</summary>
        private static void StowEnded(BoardLease lease, LeaseEnd end, string why)
        {
            if (lease?.Bot != null && states.TryGetValue(lease.Bot, out var state) && state.StowLease == lease) { state.StowLease = null; }
        }

        /// <summary>
        /// For the smoke check: every bot whose suit trip's lease is parked, with whether it sits at a turret for us, its
        /// room's clock, and the seconds since the trip's deferral was last weighed (a fresh flood clock or a parked post is
        /// acted on at the bot's next tick; a parked lease nobody weighs any more stays wrong).
        /// </summary>
        internal static System.Collections.Generic.List<(Character Bot, bool Seated, float Clock, double Since)> DeferredSuits() =>
            states.Where(p => p.Key != null && !p.Key.Removed && Gunnery.Parked(p.Value.SuitLease))
                .Select(p => (p.Key, Seated(p.Key), RoomClock(p.Key), Timing.TotalTime - p.Value.SuitCheckedAt)).ToList();
    }
}
