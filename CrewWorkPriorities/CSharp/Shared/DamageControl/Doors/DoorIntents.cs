// 2.22.8 K2 (SPEC-2.22.8 §3.2, §4.3, D-8.4). The door arbiter: every publisher (DoorControl's flood and fire rules,
// PressureDoors, Recovery.Doors, Doorways.Patrol, BuddyAid, BattleDoors) states what it wants of a door with Want, with the
// plan (a BoardJob: its appraisal, act and end) a walker would carry out; an intent lives IntentLife seconds unless stated
// again. Winner is DoorRules.Pick over a door's live intents. Publish (once a second, App/Wiring's board phase) offers one
// DoorJob per door whose winner differs from its state and has a plan: key (DoorJob, door item), class and stake from the
// winner's layer and lives, MaxHands 1; a battle intent has no plan (BattleDoors writes remotely through DoorGate). An
// offer whose winner changed, whose plan is no longer wanted or whose door a player just moved is withdrawn. The board
// spec, the grant and the end are in DoorIntents.Board.cs. With <BoardFixes doorboard="false"> (latched at round start)
// nothing is stated and the publishers run as in 2.22.7.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K2): the doors' wants, one decision per door, one DoorJob offer per door.</summary>
    internal static partial class DoorIntents
    {
        /// <summary>An intent not stated again within this many seconds is gone (the patrol states its every 2 s).</summary>
        private const double IntentLife = 2.5;
        /// <summary>Intents kept per door (one per publisher and source).</summary>
        private const int MaxIntents = 8;

        /// <summary>One door's intents and its offer.</summary>
        private sealed class Slot
        {
            /// <summary>The intents (the first <see cref="Count"/>).</summary>
            public readonly DoorIntent[] Intents = new DoorIntent[MaxIntents];
            /// <summary>Each intent's plan (null: no walker, a remote write).</summary>
            public readonly BoardJob[] Plans = new BoardJob[MaxIntents];
            /// <summary>Intents in use.</summary>
            public int Count;
            /// <summary>The intent the offer on the board was built from (Want None: no offer).</summary>
            public DoorIntent Offered;
            /// <summary>The plan of that offer.</summary>
            public BoardJob OfferedPlan;
            /// <summary>The offer as last published.</summary>
            public WorkOffer Offer;
            /// <summary>A conflict of wants on this door is counted (cleared when the wants agree again).</summary>
            public bool Conflict;
        }

        /// <summary>Each door's slot.</summary>
        private static Dictionary<Door, Slot> slots => Mine.slots;
        /// <summary>Scratch: one door's live intents for DoorRules.Pick.</summary>
        private static DoorIntent[] scratch => Mine.scratch;
        /// <summary>Scratch: doors to forget.</summary>
        private static readonly List<Door> drop = new List<Door>();
        /// <summary>&lt;BoardFixes doorboard&gt; as read at round start (null: not read yet this round).</summary>
        private static ref bool? doorSwitch => ref Mine.doorSwitch;

        /// <summary>&lt;BoardFixes doorboard&gt; as read at round start (applies next round, as jobswave2; 2.22.9: no legacy round any more).</summary>
        internal static bool SwitchOn => doorSwitch ??= Fixes.DoorBoard.On;

        /// <summary>
        /// The board decides the door jobs: &lt;BoardFixes doorboard&gt; (latched), the authority and the DoorJob kind on the board
        /// (2.22.9, D1: a kind the executor isolated is off, WorkBoard.Isolate). Never reads Executor.Spec of its own kind
        /// (BoardKinds' rule for When).
        /// </summary>
        internal static bool BoardDecides => SwitchOn && Config.IsAuthority && WorkBoard.IsOn(WorkKind.DoorJob);

        /// <summary>Doors offered this round (the round line's n).</summary>
        internal static int Offered { get => Mine.Offered; private set => Mine.Offered = value; }
        /// <summary>Of those, offers to close.</summary>
        internal static int OfferedClose { get => Mine.OfferedClose; private set => Mine.OfferedClose = value; }
        /// <summary>Of those, offers to open.</summary>
        internal static int OfferedOpen { get => Mine.OfferedOpen; private set => Mine.OfferedOpen = value; }
        /// <summary>Doors whose intents disagreed this round (counted once per disagreement).</summary>
        internal static int Conflicts { get => Mine.Conflicts; private set => Mine.Conflicts = value; }
        /// <summary>Of those, won by a Life intent against a lower layer.</summary>
        internal static int LifeWins { get => Mine.LifeWins; private set => Mine.LifeWins = value; }
        /// <summary>Of those, a tie of layer and lives decided Close (D-8.4).</summary>
        internal static int TieCloses { get => Mine.TieCloses; private set => Mine.TieCloses = value; }

        /// <summary>Round start: no intents, no offers, the switch read again.</summary>
        internal static void Reset()
        {
            slots.Clear();
            drop.Clear();
            doorSwitch = null;
            Offered = OfferedClose = OfferedOpen = Conflicts = LifeWins = TieCloses = 0;
            ResetBoard();
        }

        /// <summary>A publisher's want for <paramref name="door"/> now, without a walker (BattleDoors' remote write).</summary>
        internal static void Want(Door door, in DoorIntent intent) => Want(door, intent, null);

        /// <summary>
        /// A publisher's want for <paramref name="door"/> now with the <paramref name="plan"/> a walker carries out (its Offer's label,
        /// source, clock, site and class; its Appraise, Act, Wanted and Ended). The same publisher and source replaces its own.
        /// </summary>
        internal static void Want(Door door, in DoorIntent intent, BoardJob plan)
        {
            if (door?.Item == null || door.Item.Removed || intent.IsEmpty || !BoardDecides) { return; }
            if (!slots.TryGetValue(door, out var s))
            {
                s = new Slot();
                slots[door] = s;
            }
            int at = -1, oldest = 0;
            for (int i = 0; i < s.Count; i++)
            {
                if (s.Intents[i].Why == intent.Why && s.Intents[i].Source == intent.Source) { at = i; }
                if (s.Intents[i].At < s.Intents[oldest].At) { oldest = i; }
            }
            if (at < 0) { at = s.Count < MaxIntents ? s.Count++ : oldest; }
            s.Intents[at] = intent;
            s.Plans[at] = plan;
        }

        /// <summary>The winning intent for <paramref name="door"/> now (DoorRules.Pick over its live intents); empty when none.</summary>
        internal static DoorIntent Winner(Door door)
        {
            if (door == null || !slots.TryGetValue(door, out var s)) { return default; }
            int w = WinnerIndex(s, GameClock.Now);
            return w < 0 ? default : s.Intents[w];
        }

        /// <summary>The door has a live intent now (DoorTouch's traced lines only for these).</summary>
        internal static bool Watched(Door door) => door != null && slots.TryGetValue(door, out var s) && WinnerIndex(s, GameClock.Now) >= 0;

        /// <summary>The winner in words for the lines ("關（淹水，船 0.80 條命）"; "沒有決定").</summary>
        internal static string WinnerWords(Door door) => Words(Winner(door));

        /// <summary>An intent in words ("關（淹水，船 0.80 條命）").</summary>
        internal static string Words(in DoorIntent i) => i.IsEmpty ? "沒有決定"
            : $"{(i.Want == DoorWant.Close ? "關" : "開")}（{WhyWords(i.Why)}，{LayerWords(i.Layer)} {i.Lives:0.00} 條命）";

        /// <summary>
        /// Once a second (App/Wiring's board phase; hot path: no LINQ, no lambda, no new list): each door's intents pruned, its
        /// winner picked, one DoorJob offered or withdrawn. Board off: every offer withdrawn, nothing kept.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!BoardDecides)
            {
                if (slots.Count > 0) { WithdrawAll("門的工作板關閉"); }
                return;
            }
            drop.Clear();
            foreach (var pair in slots)
            {
                var door = pair.Key;
                var s = pair.Value;
                if (door.Item == null || door.Item.Removed)
                {
                    Withdraw(door, s, "門不見了");
                    drop.Add(door);
                    continue;
                }
                Prune(s, now);
                var lease = Leases.Holder(KeyOf(door));
                bool live = lease != null && lease.Live;
                int w = WinnerIndex(s, now);
                if (w < 0)
                {
                    Withdraw(door, s, "沒有人要動這扇門了");
                    if (!live) { drop.Add(door); }
                    continue;
                }
                var win = s.Intents[w];
                CountConflict(s, w);
                if (live)
                {
                    Keep(door, s, win);
                    continue;
                }
                var plan = s.Plans[w];
                string skip = plan == null ? "遠端寫入" : Differs(door, win.Want) ? Blocked(door, win, now) : "已經是要的樣子";
                if (skip == null && plan.Wanted != null && !plan.Wanted()) { skip = "不需要了"; }
                if (skip != null)
                {
                    Withdraw(door, s, skip);
                    continue;
                }
                Offer(door, s, win, plan);
            }
            for (int i = 0; i < drop.Count; i++) { slots.Remove(drop[i]); }
            drop.Clear();
            TrackMismatches(now);
        }

        /// <summary>A live lease's offer: kept (republished) while its want is still the winner's and its plan still wanted; else withdrawn (the lease ends).</summary>
        private static void Keep(Door door, Slot s, in DoorIntent win)
        {
            if (s.Offered.IsEmpty) { return; }
            if (s.Offered.Want != win.Want)
            {
                Withdraw(door, s, $"決定改了：{Words(win)}");
                return;
            }
            if (s.OfferedPlan?.Wanted != null && !s.OfferedPlan.Wanted())
            {
                Withdraw(door, s, "不需要了");
                return;
            }
            WorkFeed.Publish(s.Offer);
        }

        /// <summary>
        /// Publishes the door's offer from the winner and its plan: the plan's label, source, clock, site and needs; the class
        /// from the winner's layer (Rest: the plan's own); the plan's stated stake with the winner's layer and lives; one hand.
        /// </summary>
        private static void Offer(Door door, Slot s, in DoorIntent win, BoardJob plan)
        {
            var p = plan.Offer;
            var cls = win.Layer == Layer.Life ? WorkClass.Life : win.Layer == Layer.Ship ? WorkClass.Ship : p.Class;
            var ps = p.Stake;
            var stake = ps.Explicit
                ? new Stake(win.Layer, win.Lives, ps.Q, ps.WorkSeconds, ps.Prevented, ps.Points, ps.Uses)
                : new Stake(win.Layer, win.Lives, 1f, Weights.Default.WorkDoor);
            var offer = new WorkOffer(KeyOf(door), p.Label, p.Source, LeaseRules.ClassValue(cls), p.Clock, p.SiteHull, cls, p.Needs, p.Continuity,
                0, 1, p.Ttl, p.Hard, p.Floor, false, stake);
            if (s.Offered.IsEmpty)
            {
                Offered++;
                if (win.Want == DoorWant.Close) { OfferedClose++; }
                else { OfferedOpen++; }
            }
            s.Offered = win;
            s.OfferedPlan = plan;
            s.Offer = offer;
            WorkFeed.Publish(offer);
        }

        /// <summary>Withdraws the door's offer (resolved Gone: a lease on it ends).</summary>
        private static void Withdraw(Door door, Slot s, string why)
        {
            if (s.Offered.IsEmpty) { return; }
            s.Offered = default;
            s.OfferedPlan = null;
            WorkFeed.Resolve(KeyOf(door), WorkOutcome.Gone, why);
        }

        /// <summary>Every offer withdrawn and every slot forgotten (the board stopped deciding).</summary>
        private static void WithdrawAll(string why)
        {
            foreach (var pair in slots) { Withdraw(pair.Key, pair.Value, why); }
            slots.Clear();
        }

        /// <summary>
        /// Why the winner can't be offered now (null: it can): the door broken, stuck or jammed; a player moved it within
        /// DoorRules.TouchSeconds, or within PlayerHold unless the winner is Life (the gate would refuse the write: D-8.28).
        /// </summary>
        private static string Blocked(Door door, in DoorIntent win, double now)
        {
            if (door.IsBroken || door.IsStuck || door.IsJammed) { return "門壞了或卡死"; }
            // Recheck 2 (r2b-1): an unknown source is treated as a player's move (the gate refuses it the same way).
            if (!DoorTouch.Last(door, out var source, out double at) || !DoorRules.PlayerLike(source)) { return null; }
            double ago = now - at;
            if (ago < DoorRules.TouchSeconds) { return "玩家剛動過"; }
            return ago < DoorRules.PlayerHold && win.Layer != Layer.Life ? "玩家剛動過（不是人命）" : null;
        }

        /// <summary>The door is not as <paramref name="want"/> says (Open: shut; Close: open).</summary>
        private static bool Differs(Door door, DoorWant want) => want == DoorWant.Open ? !door.IsOpen : door.IsOpen;

        /// <summary>Drops the intents older than <see cref="IntentLife"/> (order kept).</summary>
        private static void Prune(Slot s, double now)
        {
            int n = 0;
            for (int i = 0; i < s.Count; i++)
            {
                if (now - s.Intents[i].At > IntentLife) { continue; }
                s.Intents[n] = s.Intents[i];
                s.Plans[n] = s.Plans[i];
                n++;
            }
            for (int i = n; i < s.Count; i++) { s.Plans[i] = null; }
            s.Count = n;
        }

        /// <summary>The index of the door's winning live intent (DoorRules.Pick; −1: none live).</summary>
        private static int WinnerIndex(Slot s, double now)
        {
            int n = 0;
            for (int i = 0; i < s.Count; i++)
            {
                if (now - s.Intents[i].At <= IntentLife) { scratch[n++] = s.Intents[i]; }
            }
            if (n == 0) { return -1; }
            var win = DoorRules.Pick(new System.ReadOnlySpan<DoorIntent>(scratch, 0, n));
            if (win.IsEmpty) { return -1; }
            for (int i = 0; i < s.Count; i++)
            {
                if (s.Intents[i].Why == win.Why && s.Intents[i].Source == win.Source && now - s.Intents[i].At <= IntentLife) { return i; }
            }
            return -1;
        }

        /// <summary>A disagreement of wants on the door, counted once until they agree again (Life win, tie closed).</summary>
        private static void CountConflict(Slot s, int w)
        {
            var win = s.Intents[w];
            int loser = -1;
            for (int i = 0; i < s.Count; i++)
            {
                if (s.Intents[i].Want != win.Want && (loser < 0 || s.Intents[i].Layer < s.Intents[loser].Layer)) { loser = i; }
            }
            if (loser < 0)
            {
                s.Conflict = false;
                return;
            }
            if (s.Conflict) { return; }
            s.Conflict = true;
            Conflicts++;
            var l = s.Intents[loser];
            if (win.Layer == Layer.Life && l.Layer != Layer.Life) { LifeWins++; }
            if (win.Layer == l.Layer && win.Lives == l.Lives && win.Want == DoorWant.Close) { TieCloses++; }
        }

        /// <summary>The strongest live intent on <paramref name="door"/> that wants the other way (empty: none), for the grant line.</summary>
        private static DoorIntent Loser(Door door, DoorWant want)
        {
            if (door == null || !slots.TryGetValue(door, out var s)) { return default; }
            int best = -1;
            for (int i = 0; i < s.Count; i++)
            {
                var c = s.Intents[i];
                if (c.Want == want || c.IsEmpty) { continue; }
                if (best < 0 || c.Layer < s.Intents[best].Layer || (c.Layer == s.Intents[best].Layer && c.Lives > s.Intents[best].Lives)) { best = i; }
            }
            return best < 0 ? default : s.Intents[best];
        }

        /// <summary>The door whose DoorJob key is <paramref name="key"/> among the slots (null: none).</summary>
        private static Door DoorOf(WorkKey key)
        {
            foreach (var pair in slots)
            {
                if (pair.Key.Item != null && pair.Key.Item.ID == key.Target) { return pair.Key; }
            }
            return null;
        }

        /// <summary>The plan of the door's offer now (null: none).</summary>
        private static BoardJob OfferedPlan(Door door) => door != null && slots.TryGetValue(door, out var s) ? s.OfferedPlan : null;

        /// <summary>The intent of the door's offer now (empty: none).</summary>
        private static DoorIntent OfferedIntent(Door door) => door != null && slots.TryGetValue(door, out var s) ? s.Offered : default;

        /// <summary>The door's DoorJob key.</summary>
        private static WorkKey KeyOf(Door door) => new WorkKey(WorkKind.DoorJob, door.Item.ID);

        /// <summary>A publisher in words.</summary>
        private static string WhyWords(DoorWhy why) => why switch
        {
            DoorWhy.Flood => "淹水",
            DoorWhy.Fire => "火災",
            DoorWhy.Pressure => "關門保乾",
            DoorWhy.Restore => "收尾重開",
            DoorWhy.Patrol => "巡門",
            DoorWhy.Rescue => "救卡住的人",
            _ => "戰鬥門",
        };

        /// <summary>A layer in words.</summary>
        private static string LayerWords(Layer layer) => layer == Layer.Life ? "人命" : layer == Layer.Ship ? "船" : "其他";
    }
}
