using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The warden's second (2.21.0, IMPL 5.5): its swap read and logged, its walk, fetch and leash (the tether set every
    /// second), danger (close early, then 2.20.7), done ("撐得住了") or the next leftover staged, the relief rule (a life of
    /// its own to save: hand over, close early, or say it on the radio), the sticky recall (the warden's other work parked
    /// and resumed after the swap), the player at the controls, and what the smoke checks read.
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>A rod in hand farther than this many seconds from the reactor doesn't say the recall line (it is next to it).</summary>
        private const float RecallSayWalk = 3f;

        /// <summary>One warden's second, after <see cref="Assess"/> (the lease is live).</summary>
        private static void TickWarden(Warden w, FuelPlan plan, double now)
        {
            var watch = w.Watch;
            var v = watch.View;
            var bot = w.Lease.Bot;
            var hull = watch.Item.CurrentHull;
            if (bot == null || bot.Removed || bot.IsDead || hull == null)
            {
                Release(w, LeaseEnd.Released, "留守的人不在了");
                return;
            }
            var o = w.Objective;
            if (o != null && !double.IsNaN(o.SwappedAt) && o.State == FuelWatchState.Swapped) { SwapDone(w, now); }
            w.Walk = HullChart.Seconds(bot, hull);
            w.Fetch = FetchOf(w);
            w.Leash = FuelClock.Leash(Settings.Leash, v.Safe, Settings.Margin, w.Fetch);
            Leases.SetTether(w.Lease, hull, w.Leash, "在顧反應爐");
            if (w.Walk < w.BestWalk - 0.5f)
            {
                w.BestWalk = w.Walk;
                w.BestWalkAt = now;
            }
            if (v.Danger != null)
            {
                DangerOut(w, now);
                return;
            }
            if (!v.Needs)
            {
                // After a swap the rods last past the horizon again: done ("撐得住了"); anything else ends it with its reason.
                if (w.Swaps > 0 && v.Blocked == null && v.Idle != null && v.Idle.StartsWith("還久"))
                {
                    string lasts = float.IsInfinity(v.Expected) ? "" : $"（換上的可燒 {v.Expected / 60f:0} 分鐘）";
                    Journal.Note(Journal.Fuel, $"{Label(watch.Item)}：撐得住了{lasts} → {bot.Name} 不用再留守");
                    Release(w, LeaseEnd.Done, "撐得住了");
                }
                else { Release(w, LeaseEnd.Released, v.Blocked ?? v.Idle ?? "不用留守了"); }
                return;
            }
            if (o != null && o.Failure != null && Failed(w, o, now)) { return; }
            bool lost = w.Rod == null || w.Rod.Removed || watch.Container.Inventory.Contains(w.Rod) || (w.Rod.GetRootInventoryOwner() is Character holder && holder != bot);
            if (lost && (w.Rod != null || now - w.StagedAt >= NextRodEvery)) { StageRod(w); }
            if (NoRod(w, now)) { return; }
            ClaimRod(w);
            if (Parked(w))
            {
                SyncObjective(w);
                return;
            }
            if (Relieved(w) || LifeFirst(w, now)) { return; }
            UpdateRecall(w, now);
            PlayerLine(w);
            Sample(w);
            SyncObjective(w);
        }

        /// <summary>The objective's inputs for this second.</summary>
        private static void SyncObjective(Warden w)
        {
            var o = w.Objective;
            if (o == null) { return; }
            var v = w.Watch.View;
            if (o.State == FuelWatchState.Swapped && w.Rod != null) { o.Restage(); }
            o.Rod = w.Rod;
            o.InCabinet = w.Cabinet != null;
            o.Worn = v.Critical;
            o.SwapAt = v.OthersCarry ? Settings.SwapAt : Settings.LastSwapAt;
            o.Recall = w.Recalled;
            o.ExpectedBurn = v.Critical != null && v.Expected > 0f && !float.IsInfinity(v.Expected) ? v.Critical.Condition / v.Expected : 0f;
            o.ReliefSeconds = ReliefSeconds(w);
            var item = w.Watch.Item;
            o.PlayerHandles ??= () => PlayerHandling(item);
        }

        /// <summary>The swap the objective did since the last second: counted, logged, what came out put away, the parked work resumed.</summary>
        private static void SwapDone(Warden w, double now)
        {
            var o = w.Objective;
            if (o == null || double.IsNaN(o.SwappedAt) || o.State != FuelWatchState.Swapped || o.Loaded == null) { return; }
            var bot = w.Lease.Bot;
            var watch = w.Watch;
            watch.View.TouchedAt = now;
            w.Swaps++;
            w.Failures = 0;
            w.Wasted += o.PulledPercent;
            swapCount++;
            pulledSum += o.PulledPercent;
            if (o.PulledSeconds <= 0f) { lateSwaps++; }
            if (o.Early) { earlySwaps++; }
            NoteSwap(watch, o, bot);
            var pulled = o.Pulled;
            bool spent = pulled != null && !WantsToBurn(pulled);
            string loaded = $"{o.Loaded.Name}（{o.Loaded.ConditionPercentage:0}%）";
            if (o.Early && w.DangerSwap)
            {
                Journal.Note(Journal.Fuel, $"{Label(watch.Item)}：{o.EarlyWhy} → {bot.Name} 先換上 {loaded}，剩 {o.PulledPercent:0}% 的{(spent ? "交給回收" : "放回燃料棒的家，之後再燒")}");
            }
            else if (o.Early)
            {
                Journal.Note(Journal.Fuel, $"{bot.Name} {o.EarlyWhy}，人在爐邊 → 先提早換上 {loaded}，剩 {o.PulledPercent:0}% 的{(spent ? "交給回收" : "放回燃料棒的家待燒完")}");
                Speech.Say(bot, Talk.Report, Topic.Damage, Lines.Get("fuel.early", "要走了，燃料棒我先提早換掉，剩的放回去。"), $"cwpfuelearly{watch.Item.ID}", 30f, fresh: true);
            }
            else
            {
                Journal.Note(Journal.Fuel, $"{Label(watch.Item)}：{bot.Name} 在剩 {o.PulledPercent:0.0}%（約 {o.PulledSeconds:0} 秒）時換上 {loaded}，舊的{(spent ? "交給回收" : "放回燃料棒的家")}" +
                    $"｜這一段留守 {(now - w.Since) / 60.0:0} 分鐘、換了 {w.Swaps} 根、浪費 {w.Wasted:0.0}%");
            }
            if (Settings.PutAway) { QueueStow(bot, o.TakenOut.ToList(), now); }
            else if (bot.AIController is HumanAIController ai) { foreach (var rod in o.TakenOut.Where(r => !r.Removed)) { ai.StoreItem(rod); } }
            o.TakenOut.Clear();
            o.Loaded = null;
            if (w.Claimed && w.Rod != null) { CarryLedger.Release(bot, w.Rod, WardenOwner); }
            w.Rod = null;
            w.Cabinet = null;
            w.Claimed = false;
            w.Recalled = w.RecallFar = false;
            w.PlayerSaid = w.HandoffSaid = false;
            ResumeOther(w);
        }

        /// <summary>The work the recall parked goes on.</summary>
        private static void ResumeOther(Warden w)
        {
            var other = w.ParkedOther;
            w.ParkedOther = null;
            if (other != null && other.State == LeaseState.Parked && Leases.Holder(other.Key) == other) { Leases.Resume(other); }
        }

        /// <summary>A relief of a big crew reached the reactor's room: the warden hands over.</summary>
        private static bool Relieved(Warden w)
        {
            var relief = w.Relief;
            if (relief == null) { return false; }
            if (relief.Removed || relief.IsDead)
            {
                w.Relief = null;
                return false;
            }
            if (HullChart.Seconds(relief, w.Watch.Item.CurrentHull) > 3f) { return false; }
            PutDown(w);
            reliefs++;
            Note(w.Watch, WardenEvent.Relief, w.Lease.Bot, relief.Name);
            Release(w, LeaseEnd.Relieved, $"交給 {relief.Name}");
            return true;
        }

        /// <summary>
        /// The relief rule (IMPL 5.5): the warden holds an unparked Life or Ship lease of its own and the rod wouldn't last
        /// that work (60 s) plus the walk back and the margin: the next-best bot takes the reactor; nobody → close early at
        /// the reactor, else released with the radio line and 2.20.7 runs.
        /// </summary>
        private static bool LifeFirst(Warden w, double now)
        {
            var bot = w.Lease.Bot;
            var held = Leases.Of(bot);
            var v = w.Watch.View;
            if (held == null || held == w.Lease || held.Class > WorkClass.Ship || !(v.Safe < 60f + w.Walk + Settings.Margin)) { return false; }
            string what = WorkFeed.TryGet(held.Key, out var entry) && entry != null && entry.Offer.Label.Length > 0 ? entry.Offer.Label : WorkKinds.Label(held.Kind);
            var next = NextBest(w);
            var item = w.Watch.Item;
            if (next != null)
            {
                PutDown(w);
                reliefs++;
                Note(w.Watch, WardenEvent.Relief, bot, next.Name);
                Journal.Note(Journal.Fuel, $"{bot.Name} 去救人（{what}），反應爐交給 {next.Name}（最快 {v.Safe:0} 秒燒完）");
                string where = w.Cabinet != null ? Lines.Get("fuel.where.cabinet", "櫃子裡") : Lines.Get("fuel.where.reactor", "反應爐旁邊");
                Speech.Say(bot, Talk.Report, Topic.Damage, Lines.Get("fuel.relief", "[name]，反應爐交給你，下一根在[where]。", ("name", next.Name), ("where", where)),
                    $"cwpfuelrelief{item.ID}", 30f, fresh: true);
                Release(w, LeaseEnd.Relieved, $"去救人（{what}），交給 {next.Name}");
                return true;
            }
            if (CloseEarly(w, $"要去{what}"))
            {
                Release(w, LeaseEnd.Released, $"要去{what}，先提早換好");
                return true;
            }
            Speech.Say(bot, Talk.Help, Topic.Damage, Lines.Get("fuel.called", "我被叫走了，反應爐燃料棒大約 [n] 秒後燒完，誰去顧一下？", ("n", $"{v.Expected:0}")),
                $"cwpfuelcalled{item.ID}", 60f, crew: true);
            Journal.Note(Journal.Fuel, $"{bot.Name} 去救人（{what}），沒人能接手反應爐、人也不在爐邊 → 照 2.20.7（最快 {v.Safe:0} 秒燒完）");
            PutDown(w);
            Release(w, LeaseEnd.Fallback, $"去救人（{what}），沒人接手");
            return true;
        }

        /// <summary>The bot the board would pick next for this reactor (lowest cost, not the warden), null: nobody.</summary>
        private static Character NextBest(Warden w)
        {
            var watch = w.Watch;
            var hull = watch.Item.CurrentHull;
            var offer = OfferFor(watch);
            var need = WardenNeedFor(hull, offer.Class);
            Character best = null;
            float bestCost = float.PositiveInfinity;
            foreach (var c in Character.CharacterList)
            {
                if (c == w.Lease.Bot || !Config.IsManagedBot(c) || Roster.WhyNot(c, need) != null) { continue; }
                float cost = WardenCost(c, offer);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>
        /// The recall (sticky, IMPL 5.2): when the walk back, the fetch and the margin no longer fit in the safe seconds, or
        /// the warden is beyond the leash; it ends at the swap, or when there is time again (30 s to spare; a recall for the
        /// leash also needs the warden within half of it). The warden's less important work is parked till after the swap.
        /// </summary>
        private static void UpdateRecall(Warden w, double now)
        {
            var v = w.Watch.View;
            var bot = w.Lease.Bot;
            if (!w.Recalled)
            {
                if (!FuelClock.MustRecall(w.Walk, w.Fetch, Settings.Margin, v.Safe, Settings.Leash)) { return; }
                w.Recalled = true;
                w.RecallFar = w.Walk > Settings.Leash && w.Walk + w.Fetch + Settings.Margin < v.Safe;
                w.RecalledAt = now;
                w.BestWalk = w.Walk;
                w.BestWalkAt = now;
                recalls++;
                Note(w.Watch, WardenEvent.Recall, bot, $"{w.Walk:0} 秒");
                var other = Leases.Of(bot);
                string parked = "";
                if (other != null && other != w.Lease && other.Class > WorkClass.Ship)
                {
                    Leases.Park(other, "回去換燃料棒");
                    w.ParkedOther = other;
                    parked = $"（擱下：{WorkKinds.Label(other.Kind)}，之後回來接著做）";
                }
                else if (ManagerOf(bot)?.CurrentObjective is AIObjective current && current != w.Objective && current is not AIObjectiveIdle)
                {
                    parked = $"（擱下：{current.DebugTag}）";
                }
                if (bot.AIController is HumanAIController ai) { ai.SortTimer = 0f; }
                if (w.Walk > RecallSayWalk)
                {
                    Journal.Note(Journal.Fuel, $"{bot.Name} 回反應爐：最快剩 {v.Safe:0} 秒，走回去 {w.Walk:0} 秒{parked}");
                    Speech.Say(bot, Talk.Report, Topic.Damage, Lines.Get("fuel.recall", "燃料棒快燒完了，我回去換。"), $"cwpfuelrecall{w.Watch.Item.ID}", 60f, fresh: true);
                }
                return;
            }
            bool time = v.Safe >= w.Walk + w.Fetch + Settings.Margin + 30f;
            bool near = !w.RecallFar || w.Walk <= Settings.Leash / 2f;
            if (!time || !near) { return; }
            w.Recalled = w.RecallFar = false;
            w.NearAt = now;
            Note(w.Watch, WardenEvent.Near, bot, $"{v.Safe:0} 秒");
            ResumeOther(w);
        }

        /// <summary>A player at the controls hears once, at about 20 s left, that the next rod is at hand; again at the swap point if it was left to them.</summary>
        private static void PlayerLine(Warden w)
        {
            var player = PlayerWatch.AtItem(w.Watch.Item);
            var v = w.Watch.View;
            var o = w.Objective;
            if (player == null)
            {
                w.PlayerSaid = false;
                return;
            }
            string line = Lines.Get("fuel.player", "[player]，燃料棒剩 [n] 秒，下一根在我這。", ("player", player.Name), ("n", $"{Math.Max(0f, v.Expected):0}"));
            // The swap point came while the player handled the rods: said once more, the swap left to them.
            if (o != null && o.HandedOff && !w.HandoffSaid)
            {
                w.HandoffSaid = true;
                Speech.Say(w.Lease.Bot, Talk.Report, Topic.Damage, line, $"cwpfuelhandoff{w.Watch.Item.ID}", 30f, fresh: true);
                return;
            }
            if (w.PlayerSaid || v.Expected > 20f) { return; }
            w.PlayerSaid = true;
            Speech.Say(w.Lease.Bot, Talk.Report, Topic.Damage, line, $"cwpfuelplayer{w.Watch.Item.ID}", 30f, fresh: true);
        }

        /// <summary>A player at the controls handled the reactor's rods in the last 10 s (the warden leaves the swap to them).</summary>
        private static bool PlayerHandling(Item reactor) =>
            watches.TryGetValue(reactor, out var watch) && PlayerWatch.AtItem(reactor) != null && Timing.TotalTime - watch.ContentsChangedAt < 10.0;

        /// <summary>The rods in the reactor changed not by the warden while a player was at the controls (the player handled them).</summary>
        private static void NoteContents(Watch watch, double now)
        {
            int hash = 17;
            foreach (var item in watch.Container.Inventory.AllItems) { hash = hash * 31 + item.ID; }
            if (hash == watch.Contents) { return; }
            watch.Contents = hash;
            // The warden's own swap happens between ticks (its SwappedAt), before SwapDone marks it: not the player's handling.
            double touched = watch.View.TouchedAt;
            if (WardenAt(watch.Item)?.Objective is AIObjectiveFuelWatch o && !double.IsNaN(o.SwappedAt)) { touched = Math.Max(touched, o.SwappedAt); }
            if (now - touched > 2.0 && PlayerHere(watch.Item)) { watch.ContentsChangedAt = now; }
        }

        /// <summary>Hold time and far work (smoke S5) since the grant, sampled once a second.</summary>
        private static void Sample(Warden w)
        {
            var o = w.Objective;
            if (o?.State == FuelWatchState.Hold)
            {
                w.HoldSeconds += 1f;
                holdSeconds += 1f;
            }
            var bot = w.Lease.Bot;
            if (w.FarNoted || (bot.CurrentHull != null && WorldState.IsAboard(bot, Submarine.MainSub))) { return; }
            w.FarNoted = true;
            Note(w.Watch, WardenEvent.FarWork, bot, ManagerOf(bot)?.CurrentObjective?.DebugTag ?? "?");
        }

        /// <summary>
        /// The warden's state goes (after its lease ended, or without a lease any more): the early swap already done or not,
        /// its pocket rod put down, its objective removed, the parked work resumed; recorded for the smoke check.
        /// </summary>
        private static void Finish(Warden w, LeaseEnd end, string why, bool early)
        {
            var watch = w.Watch;
            var bot = w.Lease.Bot;
            var v = watch.View;
            // The pocket rod: put down aboard when it leaves for good (an order, off the sub, a life far away), else taken home.
            if (!early && bot != null && !bot.Removed && !StowRod(w)) { PutDown(w); }
            if (w.Claimed && w.Rod != null && bot != null) { CarryLedger.Release(bot, w.Rod, WardenOwner); }
            ResumeOther(w);
            var manager = ManagerOf(bot);
            if (w.Objective != null)
            {
                w.Objective.Abandon = true;
                manager?.Objectives.Remove(w.Objective);
            }
            if (wardens.TryGetValue(watch.Item, out var current) && current == w) { wardens.Remove(watch.Item); }
            double now = Timing.TotalTime;
            bool covered = early || (w.Objective != null && !double.IsNaN(w.Objective.SwappedAt) && now - w.Objective.SwappedAt < 10.0) || end == LeaseEnd.Done;
            NoteEnd(watch, bot, v.Expected, covered, $"{end}：{why}");
            if (w.Ending == null && !early) { Journal.Note(Journal.Fuel, $"{bot?.Name ?? "?"} 不再顧 {watch.Item.Name}（{why}）"); }
        }

        /// <summary>A warden state with no lease behind it any more: cleared here (no early swap: the board is gone or the reactor is).</summary>
        private static void Forget(Warden w, string why) => Finish(w, LeaseEnd.Reset, why, early: false);

    }
}
