using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The warden's next rod (2.21.0, IMPL 5.5): chosen for it (leftovers that outlast the staging round trip first),
    /// reserved in its home cabinet beside the reactor or carried in its pocket under a carry-ledger claim, the fetch time
    /// the recall counts, and the pocket rod put down (into a fuel container in the reactor's room, else on the floor,
    /// aboard) when the warden leaves for an order, far work, a life or danger.
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>
        /// Stages the next rod (IMPL 5.5): chosen for this warden (leftovers that outlast the staging round trip first); with
        /// stage="auto" a rod lying in its own home cabinet within &lt;stagewalk&gt; of the reactor stays there reserved, with
        /// "cabinet" any cabinet, otherwise the warden puts it in its pocket (the carry ledger keeps it there).
        /// </summary>
        private static void StageRod(Warden w)
        {
            var watch = w.Watch;
            var bot = w.Lease.Bot;
            if (w.Rod != null && w.Claimed) { CarryLedger.Release(bot, w.Rod, WardenOwner); }
            w.Rod = null;
            w.Cabinet = null;
            w.Claimed = false;
            w.StagedAt = Timing.TotalTime;
            var rod = ChooseRod(watch, bot, WardenPlanFor(watch));
            if (rod == null) { return; }
            w.Rod = rod;
            if (rod.GetRootInventoryOwner() == bot) { return; }
            if (rod.GetRootInventoryOwner() is not Character && rod.Container is Item box && box.GetComponent<Reactor>() == null && InCabinet(w, rod, box)) { w.Cabinet = box; }
            w.Objective?.Restage();
        }

        /// <summary>Whether the rod stays reserved where it lies (by &lt;ReactorFuel stage&gt;).</summary>
        private static bool InCabinet(Warden w, Item rod, Item box)
        {
            if (Settings.Stage == "pocket") { return false; }
            if (Settings.Stage == "cabinet") { return true; }
            var hull = w.Watch.Item.CurrentHull;
            return Storage.HomeFor(rod, w.Lease.Bot)?.Item == box && box.CurrentHull != null && HullChart.Seconds(box.CurrentHull, hull) <= Settings.StageWalk;
        }

        /// <summary>The pocket rod is claimed on the carry ledger while its warden holds the lease unparked (the tidying leaves it).</summary>
        private static void ClaimRod(Warden w)
        {
            var bot = w.Lease.Bot;
            if (w.Claimed || w.Rod == null || w.Rod.GetRootInventoryOwner() != bot) { return; }
            var reactor = w.Watch.Item;
            CarryLedger.Claim(bot, w.Rod, WardenOwner, $"下一根燃料棒（{reactor.Name}）", () => IsWarden(bot, reactor));
            w.Claimed = true;
            w.Cabinet = null;
        }

        /// <summary>Seconds to fetch the next rod: 0 in the pocket, the cabinet's walk to the reactor (+2 s to take it), else the walk from wherever it lies.</summary>
        private static float FetchOf(Warden w)
        {
            var hull = w.Watch.Item.CurrentHull;
            var rod = w.Rod ?? w.Watch.View.Next;
            if (rod == null) { return Settings.StageWalk * 2f; }
            if (rod.GetRootInventoryOwner() == w.Lease.Bot) { return 0f; }
            var at = rod.CurrentHull;
            float s = at == null ? float.PositiveInfinity : HullChart.Seconds(at, hull);
            return float.IsInfinity(s) ? Settings.StageWalk * 2f : s + 2f;
        }

        /// <summary>
        /// The lease ended while the warden stays aboard and free (no order, no life far away): its pocket rod goes home with
        /// the put-away (2.20.7's QueueStow) instead of onto the floor. False when it doesn't apply (then <see cref="PutDown"/>).
        /// </summary>
        private static bool StowRod(Warden w)
        {
            var bot = w.Lease.Bot;
            var rod = w.Rod;
            if (!Settings.PutAway || bot == null || bot.IsDead || rod == null || rod.Removed || rod.GetRootInventoryOwner() != bot || LeavesForGood(w)) { return false; }
            if (w.Claimed) { CarryLedger.Release(bot, rod, WardenOwner); }
            w.Claimed = false;
            QueueStow(bot, new[] { rod }, Timing.TotalTime);
            w.Rod = null;
            w.Cabinet = null;
            return true;
        }

        /// <summary>
        /// Pocket rod down (the lease parks or ends for an order, far work, a life, danger): into a fuel container in the
        /// reactor's room the warden can reach now (it stays reserved there), else onto the floor where it stands, aboard.
        /// </summary>
        private static void PutDown(Warden w)
        {
            var bot = w.Lease.Bot;
            var rod = w.Rod;
            if (rod == null || rod.Removed || rod.GetRootInventoryOwner() != bot) { return; }
            if (w.Claimed) { CarryLedger.Release(bot, rod, WardenOwner); }
            w.Claimed = false;
            var hull = w.Watch.Item.CurrentHull;
            if (hull != null && bot.CurrentHull == hull)
            {
                foreach (var item in Item.ItemList)
                {
                    // Not a bag someone carries (its own toolbelt would keep the rod in its pocket).
                    if (item.CurrentHull != hull || item == w.Watch.Item || item.Removed || item.GetComponent<Reactor>() != null || item.GetRootInventoryOwner() is Character) { continue; }
                    var box = item.GetComponent<ItemContainer>();
                    if (box?.Inventory == null || !FuelShelf(item, box, rod) || !bot.CanInteractWith(item)) { continue; }
                    if (box.Inventory.TryPutItem(rod, bot))
                    {
                        w.Cabinet = item;
                        return;
                    }
                }
            }
            if (WorldState.IsAboard(bot, Submarine.MainSub)) { rod.Drop(bot); }
            w.Rod = null;
            w.Cabinet = null;
        }

        /// <summary>
        /// A place a rod may be left: a container whose own list names it (a fuel rod cabinet, the rod's home), never a
        /// machine (a fabricator's or deconstructor's input takes anything and would use it up) nor an anything-goes stash.
        /// </summary>
        private static bool FuelShelf(Item item, ItemContainer box, Item rod)
        {
            if (item.GetComponent<Fabricator>() != null || item.GetComponent<Deconstructor>() != null) { return false; }
            if (!box.CanBeContained(rod)) { return false; }
            return box.ContainableItems is { Count: > 0 } list && list.Exists(r => r.MatchesItem(rod));
        }

        /// <summary>"鈾燃料棒（35%）": a rod for the log.</summary>
        private static string RodText(Item rod) => rod == null ? "（還沒選到）" : $"{rod.Name}（{rod.ConditionPercentage:0}%）";

        /// <summary>"在燃料棒櫃（保留）" / "在身上" / "（去拿）": where the staged rod is.</summary>
        private static string WhereText(Warden w)
        {
            if (w.Rod == null) { return ""; }
            if (w.Rod.GetRootInventoryOwner() == w.Lease.Bot) { return " 在身上"; }
            return w.Cabinet != null ? $" 在{w.Cabinet.Name}（保留）" : $" 在{Storage.HullName(w.Rod.CurrentHull)}（去拿到身上）";
        }
    }
}
