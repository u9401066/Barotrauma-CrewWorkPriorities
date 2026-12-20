using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The Fuel kind's spec for the work board (2.21.0, IMPL 5.4-5.5): who may be warden and at what cost (the walk to the
    /// next rod and on to the reactor, an engineer's 10 s, the way from its current work), the band of its objective,
    /// its presence, and what happens on grant (the rod job there cancelled, the tether, the rod staged, the objective),
    /// park, resume, end (the early swap, the pocket rod put down) and relief. Every callback runs at the holder's
    /// WorkBoard.Apply (its SortObjectives prefix), never inside vanilla's loops.
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>The roster's need for a warden at a reactor room: aboard, both hands, not unfit or escaping (a player order refuses it).</summary>
        private static FreeNeed WardenNeedFor(Hull hull, WorkClass cls) =>
            new FreeNeed(WorkKind.Fuel, cls, float.NaN, hull, FreeFlags.Aboard | FreeFlags.BothHands, FreeClaims.Unfit | FreeClaims.Escape);

        /// <summary>The spec's free test for an offer.</summary>
        private static FreeNeed WardenNeed(WorkOffer offer) =>
            WardenNeedFor(offer.SiteHull > 0 ? Entity.FindEntityByID((ushort)offer.SiteHull) as Hull : null, offer.Class);

        /// <summary>2.20.7's reactor checks (MayHelp): ours, hands not locked, the reactor usable by it and its room not unsafe for it.</summary>
        private static bool MayWard(Watch watch, Character c)
        {
            if (c == null || !Config.IsManagedBot(c) || c.LockHands || c.AIController is not HumanAIController ai) { return false; }
            var item = watch.Item;
            if (!item.IsInteractable(c) || !watch.Container.HasRequiredItems(c, addMessage: false)) { return false; }
            return item.CurrentHull == null || !ai.UnsafeHulls.Contains(item.CurrentHull);
        }

        /// <summary>The room of a lease's work (its offer's site), null when unknown.</summary>
        private static Hull SiteOf(BoardLease lease)
        {
            if (lease == null || !WorkFeed.TryGet(lease.Key, out var entry) || entry == null || entry.Offer.SiteHull <= 0) { return null; }
            return Entity.FindEntityByID((ushort)entry.Offer.SiteHull) as Hull;
        }

        /// <summary>
        /// A bot's cost in seconds: the walk to the chosen rod and on to the reactor (just to the reactor when it carries a
        /// loadable rod), 10 s less for an engineer, plus the way from the room of its current exclusive work; +infinity when
        /// it can't (2.20.7's reactor checks), when that work is beyond the leash and isn't less important, or when it holds a
        /// Life or Ship lease and the rod wouldn't last that work (the relief rule).
        /// </summary>
        private static float WardenCost(Character bot, WorkOffer offer)
        {
            var watch = WatchOfKey(offer.Key);
            var hull = watch?.Item.CurrentHull;
            if (hull == null || Stuck(bot) || !MayWard(watch, bot)) { return float.PositiveInfinity; }
            // 2.21.1 (surgeryroster, retired 2.22.9: always on): a surgeon at work holds no lease, but its hands are busy for minutes: never the
            // warden then (the life floor just took the tether from it; bidding it back would bounce the reactor's warden).
            if (Surgery.Operates(bot)) { return float.PositiveInfinity; }
            var v = watch.View;
            float toReactor = HullChart.Seconds(bot, hull);
            if (float.IsInfinity(toReactor)) { return float.PositiveInfinity; }
            float cost = toReactor;
            bool carries = bot.Inventory?.FindItem(i => Loadable(i, bot) && watch.Container.CanBeContained(i), recursive: true) != null;
            if (!carries && v.Next?.CurrentHull is Hull rodHull && v.Next.GetRootInventoryOwner() is not Character)
            {
                cost = HullChart.Seconds(bot, rodHull) + HullChart.Seconds(rodHull, hull);
            }
            if (Speech.IsJob(bot, "engineer")) { cost -= 10f; }
            var held = Leases.Of(bot);
            if (held != null && held.Kind != WorkKind.Fuel)
            {
                float fromSite = SiteOf(held) is Hull site ? HullChart.Seconds(site, hull) : toReactor;
                if (fromSite > Settings.Leash && held.Class <= offer.Class) { return float.PositiveInfinity; }
                if (held.Class <= WorkClass.Ship && v.Safe < 60f + toReactor + Settings.Margin) { return float.PositiveInfinity; }
                if (!float.IsInfinity(fromSite)) { cost += fromSite; }
            }
            return Math.Max(0f, cost);
        }

        /// <summary>The objective's band: 15 near, 59.7 recalled, holding or swapping; a badly hurt bot's deferral stands.</summary>
        private static float WardenBand(BoardLease lease, AIObjective objective, float ruled)
        {
            if (objective is not AIObjectiveFuelWatch watch || Casualty.Defers(lease.Bot, objective)) { return ruled; }
            return watch.Urgent ? AIObjectiveFuelWatch.RecallPriority : AIObjectiveFuelWatch.NearPriority;
        }

        /// <summary>
        /// Presence: its objective alive, and it is what the warden does now (fetching the next rod from its cabinet walks
        /// away from the reactor on the recall: that is the work, not absence), or within the leash, or recalled with the
        /// walk back still shrinking (the last 5 s).
        /// </summary>
        private static bool WardenPresent(BoardLease lease)
        {
            var w = WardenOf(lease);
            if (w?.Objective == null || !Executor.Alive(ManagerOf(lease.Bot), w.Objective)) { return false; }
            if (RosterSweep.Doing(lease.Bot, w.Objective)) { return true; }
            if (w.Walk <= w.Leash + 0.5f || w.Walk <= 3f) { return true; }
            return w.Recalled && Timing.TotalTime - w.BestWalkAt < 5.0;
        }

        /// <summary>
        /// Granted: the rod job on this reactor cancelled (never a RodJob and a FuelWatch at once), the tether set, the next
        /// rod staged, the objective created and bound; said and logged.
        /// </summary>
        private static void WardenGranted(BoardLease lease)
        {
            var watch = WatchOfKey(lease.Key);
            var bot = lease.Bot;
            var manager = ManagerOf(bot);
            var hull = watch?.Item.CurrentHull;
            if (watch == null || manager == null || hull == null)
            {
                Leases.Release(lease, LeaseEnd.Released, "反應爐不見了");
                return;
            }
            double now = Timing.TotalTime;
            if (WardenAt(watch.Item) is Warden old && old.Lease != lease) { Forget(old, "換人留守"); }
            CancelRodJob(watch, bot, now);
            var v = watch.View;
            var w = new Warden { Lease = lease, Watch = watch, Since = now, BestWalkAt = now };
            wardens[watch.Item] = w;
            v.NoWardenSince = double.NaN;
            v.FallbackSaid = null;
            StageRod(w);
            w.Walk = HullChart.Seconds(bot, hull);
            w.Fetch = FetchOf(w);
            w.Leash = FuelClock.Leash(Settings.Leash, v.Safe, Settings.Margin, w.Fetch);
            Leases.SetTether(lease, hull, w.Leash, "在顧反應爐");
            var objective = new AIObjectiveFuelWatch(bot, manager, watch.Item, watch.Reactor, watch.Container);
            w.Objective = objective;
            SyncObjective(w);
            // V1 grant: the warden's lease starts it and binds it (Executor.Bind below)
            manager.AddObjective(objective);
            Executor.Bind(lease, objective);
            stretches++;
            Note(watch, WardenEvent.Grant, bot, RodText(w.Rod));
            var critical = v.Critical;
            string left = critical == null ? "燃料棒" : $"{critical.Name} 剩 {critical.ConditionPercentage:0}%（約 {v.Expected:0} 秒，最快 {v.Safe:0} 秒）";
            Journal.Note(Journal.Fuel, $"{Label(watch.Item)}：{left}，{ModeWords(watch)} → {bot.Name} 留守：下一根 {RodText(w.Rod)}{WhereText(w)}；" +
                $"離反應爐不超過 {w.Leash:0} 秒路程，剩約 {(v.OthersCarry ? Settings.SwapAt : Settings.LastSwapAt):0.#} 秒時換");
            Speech.Say(bot, Talk.Report, Topic.Damage, Lines.Get("fuel.grant", "最後這根燃料棒我來顧，下一根我準備好了。"), $"cwpfuelgrant{watch.Item.ID}", 120f, fresh: true);
        }

        /// <summary>Why the reactor only swaps one for one, for the grant line ("滿槽只能一換一").</summary>
        private static string ModeWords(Watch watch)
        {
            string why = AddWhyNot(watch);
            return why == "沒有空槽" ? "滿槽只能一換一" : why == null ? "只能一換一" : $"{why}，只能一換一";
        }

        /// <summary>
        /// Parked (an order, a reflex, more urgent work): at the reactor with the next rod in hand and too little left for a
        /// relief, the early swap; a pocket rod doesn't leave with it for an order, far work or a life beyond the leash.
        /// </summary>
        private static void WardenParked(BoardLease lease, string why)
        {
            var w = WardenOf(lease);
            if (w == null) { return; }
            var bot = lease.Bot;
            string reason = ReasonOf(w, why);
            if (CloseEarly(w, $"被叫走（{reason}）")) { return; }
            bool away = LeavesForGood(w);
            if (away) { PutDown(w); }
            var v = w.Watch.View;
            Journal.Note(Journal.Fuel, $"{bot.Name} 被叫走（{reason}）→ 先停下留守（{w.Watch.Item.Name} 最快 {v.Safe:0} 秒燒完）");
            // On the radio only when it leaves for longer (an order, off the sub, a life far away): a reflex's park is brief.
            if (away && v.Expected < Settings.Horizon)
            {
                Speech.Say(bot, Talk.Help, Topic.Damage, Lines.Get("fuel.called", "我被叫走了，反應爐燃料棒大約 [n] 秒後燒完，誰去顧一下？", ("n", $"{v.Expected:0}")),
                    $"cwpfuelcalled{w.Watch.Item.ID}", 60f, crew: true);
            }
        }

        /// <summary>Resumed: back to minding it (the next rod staged again if it was put down).</summary>
        private static void WardenResumed(BoardLease lease)
        {
            var w = WardenOf(lease);
            if (w == null) { return; }
            if (w.Rod == null || w.Rod.Removed) { StageRod(w); }
            Journal.Note(Journal.Fuel, $"{lease.Bot.Name} 回來繼續顧 {w.Watch.Item.Name}（最快 {w.Watch.View.Safe:0} 秒燒完）");
        }

        /// <summary>Ended: the early swap if it is at the reactor and the rod is short (not after "撐得住了"), the pocket rod put down, the objective removed.</summary>
        private static void WardenEnded(BoardLease lease, LeaseEnd end, string why)
        {
            var w = WardenOf(lease);
            if (w == null) { return; }
            bool early = end != LeaseEnd.Done && CloseEarly(w, $"不再留守（{w.Ending ?? why}）");
            Finish(w, end, w.Ending ?? why, early);
        }

        /// <summary>A relief was granted (big crews): the warden hands over when it gets to the reactor.</summary>
        private static void WardenRelief(BoardLease lease, Character relief)
        {
            var w = WardenOf(lease);
            if (w == null || relief == null) { return; }
            w.Relief = relief;
            Journal.Note(Journal.Handover, $"燃料留守（{w.Watch.Item.Name}）：{lease.Bot.Name} → {relief.Name}｜等 {relief.Name} 到反應爐旁邊再交班");
        }

        /// <summary>
        /// A warden asked for far work says why it stays ("我在顧反應爐，走不開。"), at most once a minute: for the roster's
        /// tether refusal (Board/Roster calls into features only through delegates: the integrator connects it).
        /// </summary>
        internal static void SayFar(Character bot)
        {
            if (!IsWarden(bot)) { return; }
            Speech.Say(bot, Talk.Report, Topic.Damage, Lines.Get("fuel.far", "我在顧反應爐，走不開。"), $"cwpfuelfar{bot.ID}", 60f, fresh: true);
        }

        /// <summary>The words for a park: the player's order by name, else the board's reason.</summary>
        private static string ReasonOf(Warden w, string why)
        {
            var manager = ManagerOf(w.Lease.Bot);
            if (manager != null && Roster.Ordered(manager))
            {
                var order = manager.CurrentOrders.FirstOrDefault(o => o?.Objective != null);
                return order?.Name.Value is string name && name.Length > 0 ? $"玩家命令：{name}" : "玩家命令";
            }
            return string.IsNullOrEmpty(why) ? "別的事" : why;
        }

        /// <summary>The warden leaves for longer: an order, off the main sub, or a Life lease beyond the leash.</summary>
        private static bool LeavesForGood(Warden w)
        {
            var bot = w.Lease.Bot;
            var manager = ManagerOf(bot);
            if (manager != null && Roster.Ordered(manager)) { return true; }
            if (!WorldState.IsAboard(bot, Submarine.MainSub)) { return true; }
            return Leases.Of(bot) is BoardLease other && other != w.Lease && other.Class == WorkClass.Life &&
                SiteOf(other) is Hull site && HullChart.Seconds(site, w.Watch.Item.CurrentHull) > w.Leash;
        }

        /// <summary>
        /// The early swap (ladder step 2): at the reactor with the next rod in hand, the rod in hand fuller than the critical
        /// one (a short leftover never replaces a rod with more left), and the critical rod shorter than a relief's walk plus
        /// the margin; the leftover goes to the rods' home (still fuel, burnt later). True when it swapped.
        /// </summary>
        private static bool CloseEarly(Warden w, string why)
        {
            var v = w.Watch.View;
            var o = w.Objective;
            if (o == null || v.Critical == null || !HandRodOutlasts(w) || !(v.Expected < ReliefSeconds(w))) { return false; }
            o.Worn = v.Critical;
            if (!o.SwapEarly(why)) { return false; }
            SwapDone(w, Timing.TotalTime);
            return true;
        }

        /// <summary>The rod in the warden's hand has more fuel than the critical rod (rods of a reactor burn alike: more lasts longer).</summary>
        private static bool HandRodOutlasts(Warden w)
        {
            var critical = w.Watch.View.Critical;
            return w.Rod != null && !w.Rod.Removed && critical != null && w.Rod.Condition > critical.Condition;
        }

        /// <summary>
        /// How long a relief would need: the nearest other free bot's walk plus the margin; with nobody free, 2.20.7's lead
        /// (its rod job starts then), not +infinity, so a rod with minutes left is never pulled because nobody is around.
        /// </summary>
        private static float ReliefSeconds(Warden w) => Math.Min(w.Watch.View.NearestWalk + Settings.Margin, Settings.Lead);

        /// <summary>
        /// The warden is called away from the reactor (its objective's early swap on deselection only then): by an order or
        /// a reflex, or by what took over now being an emergency the recall can't outrank (vanilla's find-safety or a suit
        /// fetch for bad air, a fight, or anything at or above the recall band: the warden may be gone longer than the rod
        /// lasts). Ordinary work inside the leash (below the band) is no reason: the recall brings the warden back for it.
        /// </summary>
        internal static bool CalledAway(Character bot)
        {
            var manager = ManagerOf(bot);
            if (manager == null) { return false; }
            if (Roster.Ordered(manager) || Roster.InReflex(bot)) { return true; }
            var current = manager.CurrentObjective;
            if (current == null || current is AIObjectiveFuelWatch) { return false; }
            return current is AIObjectiveFindSafety or AIObjectiveFindDivingGear or AIObjectiveCombat || current.Priority >= AIObjectiveFuelWatch.RecallPriority;
        }

        /// <summary>
        /// The rod job on this reactor is cancelled for the warden (its bot released, its rods put away): a RodJob and a
        /// FuelWatch never hold one reactor at once.
        /// </summary>
        private static void CancelRodJob(Watch watch, Character warden, double now)
        {
            if (!jobs.TryGetValue(watch.Item, out var job)) { return; }
            jobs.Remove(watch.Item);
            var manager = ManagerOf(job.Bot);
            if (manager != null && manager.Objectives.Contains(job.Objective)) { Executor.Trips.Drop(manager, job.Objective, TripEnd.Preempted, $"改由 {warden.Name} 留守"); }
            EndErrand(job, "改由燃料留守接手");
            var held = job.Objective.TakenOut.ToList();
            var spare = job.Objective.Spare;
            if (spare != null && !spare.Removed && spare.GetRootInventoryOwner() == job.Bot) { held.Add(spare); }
            if (Settings.PutAway) { QueueStow(job.Bot, held, now); }
            Journal.Note(Journal.Fuel, $"{Label(watch.Item)}：{job.Bot.Name} 的「{job.Objective.What}」取消，改由 {warden.Name} 留守");
        }
    }
}
