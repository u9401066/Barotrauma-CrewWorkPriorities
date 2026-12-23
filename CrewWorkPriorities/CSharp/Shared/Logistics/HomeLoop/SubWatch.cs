// 2.22.1 P1 home loop: the sub watch (SPEC §4). The public members are the contract's (frozen); the Keep offer and its
// state are here, the spec's callbacks in SubWatch.Spec.cs, the watch's objective in AIObjectiveKeepWatch.cs.
using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 留船值班 (SPEC §4): while docked at home one bot holds the Keep lease, a tether aboard the sub (the reactor, fires,
    /// leaks); the station gate then lets everyone else work in the station. A reactor warden tethered aboard counts as the
    /// watch (one tether per bot), so no Keep offer is published then.
    /// </summary>
    internal static partial class SubWatch
    {
        /// <summary>The watch's leash: walking seconds from its post (the reactor's room, else the helm's) it works within.</summary>
        internal const float Leash = 30f;
        /// <summary>The Keep offer's value (Station class: it outbids every home job, §4).</summary>
        private const float OfferValue = 100f;
        /// <summary>The fewest fit managed bots at home for a watch (1 bot: none; 2: one watches, one works).</summary>
        private const int MinBots = 2;
        /// <summary>The post is looked for again this often (a reactor room doesn't move; a destroyed one does).</summary>
        private const double PostEvery = 10.0;

        /// <summary>The post as last found (null: none) and when.</summary>
        private static ref Hull post => ref Mine.post;
        /// <summary>When the post was last looked for.</summary>
        private static ref double postAt => ref Mine.postAt;
        /// <summary>Fit managed bots at home as of the last step (the watch needs <see cref="MinBots"/>).</summary>
        internal static int Fit { get => Mine.Fit; private set => Mine.Fit = value; }
        /// <summary>A watch is wanted now (docked or busy, the switch and the kind on, enough bots) as of the last step.</summary>
        internal static bool Wanted { get => Mine.Wanted; private set => Mine.Wanted = value; }
        /// <summary>Since when a wanted watch has had nobody aboard holding it (NaN: held, or not wanted).</summary>
        internal static double MissingSince { get => Mine.MissingSince; private set => Mine.MissingSince = value; }
        /// <summary>Keep grants this round (cwp_home).</summary>
        internal static int Grants { get => Mine.Grants; private set => Mine.Grants = value; }
        /// <summary>"找不到值班的位置" was said this stay.</summary>
        private static ref bool noPostSaid => ref Mine.noPostSaid;

        /// <summary>The Keep key on the main sub (empty without one).</summary>
        internal static WorkKey Key => Submarine.MainSub == null ? default : new WorkKey(WorkKind.Keep, Submarine.MainSub.ID, 0);

        /// <summary>The bot on watch now (the Keep lease's holder, or the warden standing in for it; null: none).</summary>
        public static Character Watcher
        {
            get
            {
                if (HomeLoop.Stay == HomeMode.Away) { return null; }
                return Keeper() ?? Warden();
            }
        }

        /// <summary>The bot is the sub watch.</summary>
        public static bool IsWatch(Character bot) => bot != null && bot == Watcher;

        /// <summary>
        /// A watch is held aboard: the station gate (HomeScope.MayStaff) keeps no further bot back for the sub (HomeScope.WatchHeld,
        /// wired in App/Wiring.cs). 2.22.9: &lt;HomeFixes watch&gt; is retired (always on).
        /// </summary>
        public static bool Held => Watcher != null;

        /// <summary>The live, unparked Keep lease's holder (null: none).</summary>
        private static Character Keeper()
        {
            var key = Key;
            if (key.IsEmpty) { return null; }
            var lease = Leases.Holder(key);
            return lease != null && lease.State != LeaseState.Parked ? lease.Bot : null;
        }

        /// <summary>The reactor warden whose unparked tether is aboard the main sub (null: none): it is the watch.</summary>
        internal static Character Warden()
        {
            if (Leases.TetherCount == 0 || Submarine.MainSub == null) { return null; }
            foreach (var l in Leases.Table)
            {
                if (l.Kind == WorkKind.Fuel && l.Hold == LeaseHold.Tether && l.State != LeaseState.Parked && l.TetherHull?.Submarine == Submarine.MainSub) { return l.Bot; }
            }
            return null;
        }

        /// <summary>
        /// The loop's second (HomeLoop.Step): the Keep offer while a watch is wanted and nobody else stands it (the warden
        /// counts); an ordered watch's lease handed on (the order wins, LeaseEnd.Ordered); a lease no longer wanted released
        /// with why; the missing-watch clock for I10.
        /// </summary>
        internal static void Step(HomeMode stay, double now)
        {
            var key = Key;
            Fit = FitBots();
            bool docked = stay == HomeMode.Docked || stay == HomeMode.Busy;
            Wanted = !key.IsEmpty && docked && WorkBoard.IsOn(WorkKind.Keep) && Fit >= MinBots;
            var held = key.IsEmpty ? null : Leases.Holder(key);
            if (!Wanted)
            {
                MissingSince = double.NaN;
                KeepTick(now); // 2.22.8: clears the parked mark and the widened leash with no watch
                if (stay == HomeMode.Away || stay == HomeMode.Settling) { noPostSaid = false; }
                if (key.IsEmpty) { return; }
                string why = NotWantedWords(stay);
                if (held != null) { Leases.Release(held, LeaseEnd.Released, why); }
                WorkFeed.Resolve(key, WorkOutcome.Gone, why);
                return;
            }
            var warden = Warden();
            if (warden != null)
            {
                if (held != null) { Leases.Release(held, LeaseEnd.Released, $"{warden.Name} 在顧反應爐，就是值班的人"); }
                WorkFeed.Resolve(key, WorkOutcome.Gone, "顧反應爐的人值班");
            }
            else
            {
                if (held != null && held.State == LeaseState.Parked && held.Cause == Leases.ParkCause.Ordered)
                {
                    Leases.Release(held, LeaseEnd.Ordered, "玩家命令，換人值班");
                }
                Publish(now);
            }
            KeepTick(now); // 2.22.8 keepwatch, stationpatient (SubWatch.Keep.cs)
            var watcher = Watcher;
            bool aboard = watcher != null && WorldState.IsAboard(watcher, Submarine.MainSub);
            if (aboard) { MissingSince = double.NaN; }
            else if (double.IsNaN(MissingSince)) { MissingSince = now; }
        }

        /// <summary>Publishes the Keep offer at the post (once a "找不到值班的位置" per stay when there is none).</summary>
        private static void Publish(double now)
        {
            var site = Post(now);
            if (site == null)
            {
                if (!noPostSaid)
                {
                    noPostSaid = true;
                    Journal.Note(Audit.Mechanism.HomePort, "找不到值班的位置（船上沒有反應爐、駕駛台，也找不到靠碼頭的乾房間）：這次停靠沒人留船值班");
                }
                return;
            }
            WorkFeed.Publish(new WorkOffer(Key, "留船值班", Audit.Mechanism.HomePort, OfferValue, siteHull: site.ID, cls: WorkClass.Station,
                continuity: Continuity.Continuous));
        }

        /// <summary>The watch's post: the main sub's reactor's room, else its helm's, else the rest room by the dock (cached <see cref="PostEvery"/> s).</summary>
        internal static Hull Post(double now)
        {
            if (post != null && !post.Removed && post.Submarine == Submarine.MainSub && now - postAt < PostEvery) { return post; }
            postAt = now;
            var sub = Submarine.MainSub;
            post = ItemScan.Of(ScanBucket.Reactor).FirstOrDefault(i => i.Submarine == sub && i.CurrentHull != null)?.CurrentHull
                ?? ItemScan.Of(ScanBucket.Steering).FirstOrDefault(i => i.Submarine == sub && i.CurrentHull != null)?.CurrentHull
                ?? HomeLoop.DockRoom(now);
            return post;
        }

        /// <summary>Fit managed bots at home now (able, not unfit; aboard or in our joined station).</summary>
        private static int FitBots()
        {
            int n = 0;
            foreach (var c in Roster.Bots)
            {
                if (WorldState.IsAble(c) && !Roster.Unfit(c) && HomeScope.IsAtHome(c)) { n++; }
            }
            return n;
        }

        /// <summary>Why no watch is wanted now (the released lease's and the resolved offer's words).</summary>
        private static string NotWantedWords(HomeMode stay)
        {
            if (stay == HomeMode.Leaving) { return "要出港了"; }
            if (stay == HomeMode.Away) { return "離港了"; }
            if (!WorkBoard.IsOn(WorkKind.Keep)) { return "工作板沒有值班"; }
            return Fit < MinBots ? $"能做事的 bot 不到 {MinBots} 個" : "剛靠港";
        }

        /// <summary>Round start: no post, no watch, no counts.</summary>
        internal static void Reset()
        {
            post = null;
            postAt = double.NegativeInfinity;
            Fit = 0;
            Wanted = false;
            MissingSince = double.NaN;
            Grants = 0;
            noPostSaid = false;
            current = null;
            ResetKeep();
        }
    }
}
