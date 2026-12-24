using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What a bot carries, as tidying sees it (<see cref="Units"/>: its backpack slots, and every bag it carries, bags in
    /// bags too), and the one verdict per item: kept (by a player's gift, an escort's haul, a live claim, or tidying's own
    /// list) or to go back. Tidying asks <see cref="Verdict"/>; cwp_carry, the 10-minute line and the smoke check read it.
    /// </summary>
    internal static partial class CarryLedger
    {
        /// <summary>One thing on the bot tidying can see and move: in a backpack slot, or in a bag it carries.</summary>
        internal readonly struct Unit
        {
            public readonly Item Item;
            /// <summary>The bag it sits in (null: a backpack slot).</summary>
            public readonly Item Bag;
            public readonly int Slot;
            /// <summary>The inventory the slot belongs to (the bot's, or the bag's).</summary>
            public readonly Inventory In;

            public Unit(Item item, Item bag, Inventory inventory, int slot)
            {
                Item = item;
                Bag = bag;
                In = inventory;
                Slot = slot;
            }

            /// <summary>How many items share its slot (a stack).</summary>
            public int Count => In?.GetItemsAt(Slot).Count() ?? 1;
        }

        private static readonly Identifier MobileContainer = "mobilecontainer".ToIdentifier();
        private static Dictionary<Item, double> logged => Mine.logged;
        private static Dictionary<Character, double> nextSummary => Mine.nextSummary;
        private static ref int returned => ref Mine.returned;
        private static ref int shadowed => ref Mine.shadowed;
        private const double LogHold = 600.0;

        /// <summary>
        /// Every stack tidying can see on the bot, one per slot (its first item): the backpack slots first, then the bags
        /// (<see cref="Pockets.Bags"/>) and the bags found inside those (a toolbox in the backpack), in the order they sit.
        /// </summary>
        internal static List<Unit> Units(Character bot)
        {
            var units = new List<Unit>();
            if (bot?.Inventory is not CharacterInventory inv) { return units; }
            var bags = new List<ItemContainer>(Pockets.Bags(bot, inv));
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] != InvSlotType.Any) { continue; }
                var first = inv.GetItemAt(i);
                if (first == null) { continue; }
                units.Add(new Unit(first, null, inv, i));
            }
            var seen = new HashSet<ItemContainer>();
            for (int b = 0; b < bags.Count && b < 32; b++)
            {
                var bag = bags[b];
                if (bag?.Inventory == null || !seen.Add(bag)) { continue; }
                for (int i = 0; i < bag.Inventory.Capacity; i++)
                {
                    var first = bag.Inventory.GetItemAt(i);
                    if (first == null) { continue; }
                    units.Add(new Unit(first, bag.Item, bag.Inventory, i));
                    // A bag in the bag: what's in it is seen too (else a kept toolbox hides the strays inside it).
                    if (first.HasTag(MobileContainer) && first.GetComponent<ItemContainer>() is ItemContainer inner && inner.Inventory != null && inner.DrawInventory && inner.AllowAccess && !inner.AutoInject)
                    {
                        bags.Add(inner);
                    }
                }
            }
            return units;
        }

        /// <summary>The verdict on one item: who keeps it and why, or null if nobody does (it goes back).</summary>
        internal static string KeptBy(Character bot, Item item, IReadOnlyDictionary<Item, string> kept, double now, out CarryClaim claim)
        {
            claim = null;
            if (Tidy.IsGiven(item, bot)) { return "玩家給的"; }
            if (Escort.IsHaul(item, bot)) { return "陪同帶回的（陪同自己收）"; }
            // 2.22.10.2 K3 (SPEC K3.2): a surgery tool an operation keeps is not carried back to a cabinet mid-operation (12-21:
            // Drainage and Tweezers went back to the cabinets during the operation, "歸還（沒有人要）" and vanilla's cleanup).
            if (Surgery.Keeps(item)) { return "開刀要用"; }
            // 2.23.0: the crate in its hands and what is in it are the haul's (no tidying, no carry-back in between).
            if (BulkHaul.Claims(item)) { return "整箱搬運中"; }
            claim = LiveClaim(bot, item, now);
            if (claim != null) { return $"{claim.Owner}：{claim.Reason}"; }
            if (kept.TryGetValue(item, out var why)) { return why; }
            // What it holds is kept (a medkit with the medic's medicine); a gun only for what a player mounted on it, not for its rounds or a battery (2.26.2).
            var gun = Weapons.IsWeapon(item) ? Weapons.Get(item) : null;
            if (item.OwnInventory != null && item.OwnInventory.FindAllItems(i => gun != null ? Tidy.IsGiven(i, bot) && !Weapons.TaggedFor(i.Prefab, gun) : kept.ContainsKey(i), recursive: true).Count > 0) { return "裝著要留的東西"; }
            return null;
        }

        /// <summary>
        /// The verdict on a whole slot (a stack goes back whole, TakeWholeStack): the keeper of the first item in it someone
        /// keeps, or null if nobody keeps any (a kept bandage under a stray one keeps the stack, as 2.20.6 did).
        /// </summary>
        internal static string UnitKeptBy(Character bot, Unit unit, IReadOnlyDictionary<Item, string> kept, double now)
        {
            if (unit.In == null) { return KeptBy(bot, unit.Item, kept, now, out _); }
            foreach (var item in unit.In.GetItemsAt(unit.Slot))
            {
                if (KeptBy(bot, item, kept, now, out _) is string why) { return why; }
            }
            return null;
        }

        /// <summary>Somebody keeps the item on the bot: the ledger's verdict, or (&lt;Carry ledger="shadow"/"off"&gt;) tidying's list alone.</summary>
        internal static bool Keeps(Character bot, Item item, IReadOnlyDictionary<Item, string> kept, double now) =>
            Settings.On ? KeptBy(bot, item, kept, now, out _) != null : kept.ContainsKey(item);

        /// <summary>
        /// The items tidying would put back, by the ledger: every unit with no keeper in its slot (see <see cref="UnitKeptBy"/>),
        /// backpack slots first. <paramref name="kept"/>: tidying's list (<see cref="Tidy.KeptWhy"/>). <paramref name="slotsOnly"/>:
        /// a restock waits for a backpack slot (putting something back from a bag frees none).
        /// </summary>
        internal static List<Item> Orphans(Character bot, IReadOnlyDictionary<Item, string> kept, double now, bool slotsOnly = false)
        {
            var list = new List<Item>();
            foreach (var unit in Units(bot))
            {
                if (unit.Item.Removed || (slotsOnly && unit.Bag != null) || UnitKeptBy(bot, unit, kept, now) != null) { continue; }
                list.Add(unit.Item);
            }
            return list;
        }

        /// <summary>Why an orphan goes back, in words: its last owner and how long ago that ended, or who took it and when.</summary>
        internal static string WhyBack(Character bot, Item item, double now)
        {
            var last = LastEnded(bot, item, now);
            if (last != null && !double.IsNaN(last.EndedAt) && !double.IsInfinity(last.EndedAt))
            {
                return $"擁有者 {last.Owner}，已結束 {Minutes(now - last.EndedAt)}";
            }
            var e = EntryOf(item, bot) ?? (item.Container != null ? EntryOf(item.Container, bot) : null);
            return e != null ? $"沒有人要：{e.Taker}，{Minutes(now - e.At)}前拿的" : "沒有人要：帳本沒有記錄（開局或重新載入前就在身上）";
        }

        private static string Minutes(double seconds) => seconds < 90 ? $"{Math.Max(0, seconds):0} 秒" : $"{seconds / 60:0} 分鐘";

        /// <summary>Tidying starts to put an item back: the "歸還" line (once per item every 10 minutes).</summary>
        internal static void NoteReturn(Character bot, Item item, double now)
        {
            returned++;
            if (!Settings.On || Seen(item, now)) { return; }
            var unit = item.Container != null && item.Container.GetRootInventoryOwner() == bot ? $"（在 {item.Container.Name} 裡）" : "";
            Log($"{bot.Name}：{item.Name}{unit} 歸還（{WhyBack(bot, item, now)}）", Color.LightBlue);
        }

        /// <summary>Shadow mode: what the ledger would put back that tidying today leaves (once per item every 10 minutes).</summary>
        internal static void NoteShadow(Character bot, IEnumerable<Item> ledger, ICollection<Item> today, double now)
        {
            foreach (var item in ledger)
            {
                if (today.Contains(item) || Seen(item, now)) { continue; }
                shadowed++;
                var unit = item.Container != null && item.Container.GetRootInventoryOwner() == bot ? $"（在 {item.Container.Name} 裡）" : "";
                Log($"（影子）{bot.Name}：{item.Name}{unit} 會歸還（{WhyBack(bot, item, now)}）", Color.Gray);
            }
        }

        private static bool Seen(Item item, double now)
        {
            if (logged.TryGetValue(item, out double last) && now - last < LogHold) { return true; }
            if (logged.Count > 2048) { logged.Clear(); }
            logged[item] = now;
            return false;
        }

        /// <summary>From the per-bot hook: the line "身上 N 件：有主 a、無主 b" every &lt;Carry summary&gt; seconds per bot.</summary>
        private static void SummaryLine(Character bot, double now)
        {
            if (Settings.Off || Settings.Summary <= 0f) { return; }
            if (!nextSummary.TryGetValue(bot, out double due))
            {
                // The first line a while into the round, not with everyone at the start.
                nextSummary[bot] = now + Math.Min(Settings.Summary, 120f) + bot.ID % 60;
                return;
            }
            if (now < due) { return; } // R20 instance: one bot's next summary
            nextSummary[bot] = now + Settings.Summary;
            var kept = Tidy.KeptWhy(bot);
            var units = Units(bot);
            if (units.Count == 0) { return; }
            var orphans = new List<string>();
            int owned = 0;
            foreach (var unit in units)
            {
                if (UnitKeptBy(bot, unit, kept, now) != null) { owned++; }
                else { orphans.Add(unit.Item.Name); }
            }
            string list = orphans.Count > 0 ? $"（無主：{string.Join("、", orphans.Take(6))}{(orphans.Count > 6 ? "…" : "")}）" : "";
            Log($"{bot.Name} 身上 {units.Count} 件：有主 {owned}、無主 {orphans.Count}{list}｜背包空位 {Pockets.FreeAnySlots((CharacterInventory)bot.Inventory)}、袋子空位 {Pockets.FreeBagSlots(bot)}",
                orphans.Count > 0 ? Color.LightBlue : Color.LightGreen);
        }

        /// <summary>cwp_carry [name]: each item on each managed bot (or those whose name contains the words) with owner, reason and age.</summary>
        internal static string Command(string args)
        {
            if (!Config.IsAuthority) { return "[CWP 攜帶] 只在伺服器或單人模式有資料"; }
            string filter = string.IsNullOrWhiteSpace(args) ? null : args.Trim();
            double now = GameClock.Now;
            var lines = new List<string> { $"[CWP 攜帶] 帳本 {Settings.Ledger}｜{Summary()}" };
            foreach (var bot in Character.CharacterList)
            {
                if (!Config.IsManagedBot(bot) || bot.Inventory is not CharacterInventory inv) { continue; }
                if (filter != null && bot.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) { continue; }
                var kept = Tidy.KeptWhy(bot);
                var units = Units(bot);
                lines.Add($"{bot.Name}：{units.Count} 件（背包空位 {Pockets.FreeAnySlots(inv)}、袋子空位 {Pockets.FreeBagSlots(bot)}）｜常備武器 {Sidearm.LockOf(bot)?.Name ?? "無"}");
                foreach (var unit in units)
                {
                    var item = unit.Item;
                    int count = unit.Count;
                    string keeper = UnitKeptBy(bot, unit, kept, now);
                    var e = EntryOf(item, bot);
                    string age = e != null ? $"{Minutes(now - e.At)}前，{e.Taker}" : "沒有記錄";
                    lines.Add($"  · {item.Name}{(count > 1 ? $" ×{count}" : "")} @{unit.Bag?.Name ?? "背包格"}｜{keeper ?? $"無主 → 會歸還（{WhyBack(bot, item, now)}）"}｜{age}");
                }
                foreach (var held in bot.HeldItems.Distinct())
                {
                    var e = EntryOf(held, bot);
                    lines.Add($"  · {held.Name} @手上｜{(e != null ? $"{Minutes(now - e.At)}前，{e.Taker}" : "沒有記錄")}");
                }
            }
            if (lines.Count == 1) { lines.Add(filter != null ? $"沒有名字含「{filter}」的 bot" : "沒有受管理的 bot"); }
            return string.Join("\n", lines);
        }
    }
}
