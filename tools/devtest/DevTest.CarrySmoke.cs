using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The smoke check for 2.20.7's carry ledger, run inside the round on the managed bots there are now and everything
    /// they carry (other mods' items and bags included). It asks whether the parts that must agree do: every carried item
    /// has a ledger entry or a reason tidying keeps it (the orphans named), nothing claimed is queued to go back, nothing a
    /// player gave or an escort hauls is queued, the locked weapon is on the bot and has ammo aboard (or is a melee weapon)
    /// and isn't queued, every bag-like container carried is one tidying looks into (or holds nothing stray), and vanilla's
    /// re-equip list lets go. Each failure names the bot and the item. Also a sweep of every loaded container prefab a bot
    /// could carry: which ones tidying opens (a mobilecontainer) and which it takes back whole.
    /// </summary>
    internal static partial class DevTest
    {
        private static void CarrySmoke()
        {
            var bots = Character.CharacterList.Where(c => Config.IsManagedBot(c) && c.Inventory is CharacterInventory).ToList();
            Log($"攜帶煙霧測試：受管理的 bot {bots.Count} 個｜{CarryLedger.Summary()}");
            CarryContentSweep();
            if (bots.Count == 0)
            {
                Log("攜帶：現在沒有受管理的 bot，略過身上的檢查", Color.Orange);
                return;
            }
            double now = GameClock.Now;
            var noRecord = new List<string>();
            var both = new List<string>();
            var gifts = new List<string>();
            var locks = new List<string>();
            var hidden = new List<string>();
            var listed = new List<string>();
            var guns = new List<string>();
            var bagKinds = new Dictionary<string, bool>();
            foreach (var bot in bots)
            {
                var kept = Tidy.KeptWhy(bot);
                var units = CarryLedger.Units(bot);
                var junk = Tidy.JunkFor(bot);
                var trip = Tidy.TripItem(bot);
                int owned = 0;
                foreach (var unit in units)
                {
                    var item = unit.Item;
                    if (CarryLedger.KeptBy(bot, item, kept, now, out _) != null) { owned++; }
                    if (CarryLedger.EntryOf(item, bot) == null && !kept.ContainsKey(item) && !Tidy.IsGiven(item, bot) && !Escort.IsHaul(item, bot))
                    {
                        noRecord.Add($"{bot.Name}：{item.Name}#{item.ID} @{unit.Bag?.Name ?? "背包格"}");
                    }
                }
                foreach (var item in junk.Concat(trip != null ? new[] { trip } : Enumerable.Empty<Item>()).Distinct())
                {
                    if (CarryLedger.LiveClaim(bot, item, now) is CarryLedger.CarryClaim claim) { both.Add($"{bot.Name}：{item.Name}#{item.ID}（{claim.Owner}：{claim.Reason}）"); }
                    if (Tidy.IsGiven(item, bot) || Escort.IsHaul(item, bot)) { gifts.Add($"{bot.Name}：{item.Name}#{item.ID}（{(Tidy.IsGiven(item, bot) ? "玩家給的" : "陪同帶回的")}）"); }
                }
                CheckBagReturns(bot, junk, trip, now);
                CheckLoans(bot, now);
                LockSmoke(bot, junk, locks);
                BagSmoke(bot, units, kept, now, hidden, bagKinds);
                GunSmoke(bot, units, kept, now, guns);
                if (bot.AIController is HumanAIController ai && CarryLedger.Settings.Unequipped > 0f)
                {
                    foreach (var item in ai.unequippedItems)
                    {
                        // Let go within a minute (and the 5-second hook) unless something fetches into the hands or it's clothing.
                        if (item == null || item.Removed || item.GetComponent<Wearable>() != null || CarryLedger.UnequippedSince(item) is not double since) { continue; }
                        if (now - since > CarryLedger.Settings.Unequipped + 15f && !ai.ObjectiveManager.Objectives.Any(o => o.GetSubObjectivesRecursive(true).Any(s => s is AIObjectiveGetItem { Equip: true })))
                        {
                            listed.Add($"{bot.Name}：{item.Name}#{item.ID}（{now - since:0} 秒）");
                        }
                    }
                }
                Log($"  {bot.Name}：看得到 {units.Count} 件（有主 {owned}、會歸還 {junk.Count}）｜常備武器 {Sidearm.LockOf(bot)?.Name ?? "無"}｜原版換手清單 {(bot.AIController as HumanAIController)?.unequippedItems.Count ?? 0} 件");
            }
            if (bagKinds.Count > 0) { Log($"攜帶：身上的袋子 {string.Join("、", bagKinds.Select(b => $"{b.Key}（{(b.Value ? "收納看得到裡面" : "整個收回")}）"))}"); }
            Check("攜帶：鎖定的常備武器在他身上、有彈藥（或是近戰），收納不收它", locks.Count == 0, Few(locks));
            Check($"攜帶：原版換手清單 {CarryLedger.Settings.Unequipped:0} 秒後放手（沒有要拿東西在手上的工作時）", listed.Count == 0, Few(listed));
            Check("攜帶：身上每件東西都有帳本記錄或收納要留的理由（沒有記錄的列出來）", noRecord.Count == 0, Few(noRecord));
            Check("攜帶：沒有東西同時被宣告要留又排進歸還", both.Count == 0, Few(both));
            Check("攜帶：玩家給的、陪同帶回的都不排進歸還", gifts.Count == 0, Few(gifts));
            Check("攜帶：每人最多留一把平時的槍和一把重火力，留著的彈藥都有槍能用", guns.Count == 0, Few(guns));
            Check("攜帶：身上每個像袋子的容器，收納都看得到裡面（或裡面沒有沒人要的東西）", hidden.Count == 0, Few(hidden));
        }

        /// <summary>Compare the actual return queue with the inventory tree, independent of the ledger's bag enumeration.</summary>
        private static void CheckBagReturns(Character bot, List<Item> junk, Item trip, double now)
        {
            var returning = junk.ToHashSet();
            if (trip != null) { returning.Add(trip); }
            var errors = new List<string>();
            int examined = 0;
            foreach (var holder in bot.Inventory.FindAllItems(recursive: true))
            {
                if (holder.OwnInventory == null || Weapons.IsWeapon(holder)) { continue; }
                bool gift = Tidy.IsGiven(holder, bot);
                bool queued = returning.Contains(holder);
                if (!gift && !queued) { continue; }
                foreach (var content in holder.OwnInventory.FindAllItems(recursive: true))
                {
                    examined++;
                    if ((gift && returning.Contains(content)) || (queued && (Surgery.Keeps(content) ||
                        Tidy.IsGiven(content, bot) || CarryLedger.LiveClaim(bot, content, now) != null)))
                    {
                        errors.Add($"{holder.Name}#{holder.ID} → {content.Name}#{content.ID}");
                    }
                }
            }
            if (examined > 0)
            {
                Check($"攜帶：{bot.Name} 的贈物包不拆，手術或任務中的物品不隨外包歸還（{examined} 件）", errors.Count == 0, Few(errors));
            }
        }

        /// <summary>
        /// Compare loan decisions with actual contents and the packing list, including field kits
        /// that have neither a wearable component nor a mobilecontainer tag. Never move anything.
        /// </summary>
        private static void CheckLoans(Character bot, double now)
        {
            if (!Lending.Settings.Enabled) { return; }
            var inventory = bot.Inventory.FindAllItems(recursive: true);
            var errors = new List<string>();
            var bags = Pockets.Bags(bot, (CharacterInventory)bot.Inventory);
            int packed = 0, protectedItems = 0;
            foreach (var item in inventory)
            {
                if (item.Removed || item.GetRootInventoryOwner() != bot) { continue; }
                if (bags.Any(b => b.Inventory == item.ParentInventory))
                {
                    packed++;
                    if (!Pockets.Accessible(bot, item)) { errors.Add($"{item.Container?.Name} → {item.Name}#{item.ID} 入袋後找不到"); }
                }
                bool reserved = bot.HasEquippedItem(item) || bot.HeldItems.Contains(item) || Surgery.Keeps(item) ||
                    CarryLedger.LiveClaim(bot, item, now) != null || Tidy.IsGiven(item, bot) || Escort.IsHaul(item, bot);
                for (var parent = item.Container; parent != null; parent = parent.Container)
                {
                    reserved |= DivingGear.IsDivingGear(parent) || parent.GetComponent<RangedWeapon>() != null ||
                        parent.GetComponent<RepairTool>() != null || Tidy.IsGiven(parent, bot);
                }
                if (reserved)
                {
                    protectedItems++;
                    if (Pockets.CanOffer(bot, item)) { errors.Add($"{item.Name}#{item.ID} 已有用途卻能借出"); }
                }
                if (!Pockets.CanOffer(bot, item) || !Lending.IsSurplus(bot, item) || Config.GetProfile(bot) is not Profile profile) { continue; }
                foreach (var entry in Loadout.CarryFor(bot, profile))
                {
                    if (entry.Matches(item) && inventory.Count(i => i != item && entry.Matches(i)) < entry.Count)
                    {
                        errors.Add($"{item.Name}#{item.ID} 借出後少於 {entry.Count} 件");
                    }
                }
            }
            if (packed + protectedItems > 0)
            {
                Check($"借用：{bot.Name} 身上可收納的袋內物品 {packed} 件、使用中或受保護 {protectedItems} 件", errors.Count == 0, Few(errors));
            }
        }

        /// <summary>The bot's locked sidearm: on it, usable (ammo aboard or melee), not queued to go back.</summary>
        private static void LockSmoke(Character bot, List<Item> junk, List<string> fails)
        {
            var arm = Sidearm.ArmOf(bot);
            var locked = Sidearm.LockOf(bot);
            if (!Sidearm.Settings.Lock || arm == null || locked == null) { return; }
            if (locked.Removed || locked.GetRootInventoryOwner() != bot)
            {
                fails.Add($"{bot.Name}：{locked.Name}#{locked.ID} 不在他身上");
                return;
            }
            var info = Weapons.Get(locked);
            bool melee = info == null || !info.Ranged || info.Ammo.Length == 0;
            if (!melee && Armory.CanFetch(bot) && Armory.Rated(arm, locked, bot, arm.Ammo, canFetch: true) == null) { fails.Add($"{bot.Name}：{locked.Name}#{locked.ID} 沒有彈藥，船上也拿不到"); }
            if (junk.Contains(locked)) { fails.Add($"{bot.Name}：{locked.Name}#{locked.ID} 被排進歸還"); }
            // 2.25.0: a pistol with rounds in it on the bot, and something heavier locked all the same (the review runs every 10 s).
            var pistol = Sidearm.Wears(bot, arm, locked) ? null : bot.Inventory.FindAllItems(i => Weapons.Get(i) is { Tier: WeaponTier.Sidearm, IsWeapon: true } p && Weapons.Works(i) && Armory.LoadedAmmo(i, p) > 0f, recursive: true).FirstOrDefault();
            if (pistol != null) { fails.Add($"{bot.Name}：身上有 {pistol.Name}#{pistol.ID}，鎖定的卻是 {locked.Name}#{locked.ID}（{Weapons.TierWord(info?.Tier ?? WeaponTier.None)}）"); }
        }

        /// <summary>
        /// 2.26.2: what tidying would leave on the bot, whoever asks for it: more than one everyday gun or more than one heavy one, or
        /// rounds that fit none of the guns on it, is a failure. Not counted: a player's gift, the profile's own, what a live claim keeps
        /// (a fight, an escort, something it brings to somebody).
        /// </summary>
        private static void GunSmoke(Character bot, List<CarryLedger.Unit> units, Dictionary<Item, string> kept, double now, List<string> fails)
        {
            if (Sidearm.ArmOf(bot) == null) { return; }
            var on = bot.Inventory.FindAllItems(Weapons.IsWeapon, recursive: true);
            var stay = units.Select(u => u.Item).Where(i => CarryLedger.KeptBy(bot, i, kept, now, out _) != null && !Tidy.IsGiven(i, bot) && !Tidy.IsLoadout(bot, i) &&
                !Escort.IsKit(i, bot) && (i == Sidearm.LockOf(bot) || CarryLedger.LiveClaim(bot, i, now) == null)).ToList();
            foreach (var tier in new[] { WeaponTier.Sidearm, WeaponTier.Heavy })
            {
                var several = stay.Where(i => Weapons.IsWeapon(i) && Weapons.Get(i).Tier == tier).ToList();
                if (several.Count > 1) { fails.Add($"{bot.Name}：{string.Join("、", several.Select(i => $"{i.Name}#{i.ID}"))} 都留著"); }
            }
            foreach (var rounds in stay.Where(i => !Weapons.IsWeapon(i) && i.GetComponent<Projectile>() != null && ItemCatalog.Of(i)?.AmmoFor.Count > 0))
            {
                if (!on.Any(g => Weapons.IsAmmoFor(rounds, Weapons.Get(g)))) { fails.Add($"{bot.Name}：{rounds.Name}#{rounds.ID} 沒有槍能用"); }
            }
        }

        /// <summary>
        /// Every bag-like container on the bot (it shows its slots, takes things out by hand, holds three or more, isn't a gun,
        /// tool or diving gear) whose inside tidying doesn't walk: a failure if something in it is kept by nobody.
        /// </summary>
        private static void BagSmoke(Character bot, List<CarryLedger.Unit> units, Dictionary<Item, string> kept, double now, List<string> fails, Dictionary<string, bool> kinds)
        {
            var walked = new HashSet<Inventory>(units.Select(u => u.In)) { bot.Inventory };
            var bags = Pockets.Bags(bot, (CharacterInventory)bot.Inventory);
            var slots = new HashSet<(Inventory, int)>();
            Check($"攜帶：{bot.Name} 的袋中物品每格只計一次", units.All(u => slots.Add((u.In, u.Slot))));
            foreach (var bag in bags)
            {
                Check($"攜帶：{bot.Name} 的 {bag.Item.Name} 可手動取放且不是自動注射器",
                    bag.DrawInventory && bag.AllowAccess && !bag.AutoInject && bag.Item.GetRootInventoryOwner() == bot);
                for (int slot = 0; slot < bag.Inventory.Capacity; slot++)
                {
                    if (bag.Inventory.GetItemAt(slot) != null && !slots.Contains((bag.Inventory, slot)))
                    {
                        fails.Add($"{bot.Name}：{bag.Item.Name} #{bag.Item.ID} 的第 {slot} 格不在帳本");
                    }
                }
            }
            foreach (var item in bot.Inventory.FindAllItems(recursive: true))
            {
                if (item.ParentInventory is not ItemInventory inner || inner.Container is not ItemContainer holder) { continue; }
                if (!BagLike(holder)) { continue; }
                bool seen = walked.Contains(inner);
                kinds[holder.Item.Name] = seen || (kinds.TryGetValue(holder.Item.Name, out bool before) && before);
                if (seen) { continue; }
                // Inside a holder that goes back whole (it is itself put back) is fine; a kept holder hides its strays.
                if (CarryLedger.KeptBy(bot, item, kept, now, out _) != null) { continue; }
                if (CarryLedger.KeptBy(bot, holder.Item, kept, now, out _) == null && units.Any(u => u.Item == holder.Item)) { continue; }
                fails.Add($"{bot.Name}：{item.Name}#{item.ID} 在 {holder.Item.Name}#{holder.Item.ID} 裡（收納看不到這個容器裡面）");
            }
        }

        private static bool BagLike(ItemContainer container) =>
            container.DrawInventory && container.AllowAccess && !container.AutoInject && container.Capacity >= 3 &&
            container.Item.GetComponent<RangedWeapon>() == null && container.Item.GetComponent<RepairTool>() == null && !DivingGear.IsDivingGear(container.Item);

        /// <summary>Every loaded item prefab that is a carried container: which ones tidying opens (mobilecontainer) and which go back whole.</summary>
        private static void CarryContentSweep()
        {
            int opened = 0;
            var whole = new List<string>();
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                var config = prefab.ConfigElement;
                if (config == null) { continue; }
                var container = config.Elements().FirstOrDefault(e => e.Name.ToString().Equals("ItemContainer", System.StringComparison.OrdinalIgnoreCase));
                if (container == null || container.GetAttributeInt("capacity", 0) < 3) { continue; }
                // Carried: it can be picked up into a hand, a backpack slot or the bag slot.
                var pick = config.Elements().FirstOrDefault(e => e.Name.ToString() is "Pickable" or "Holdable" or "Wearable" or "MeleeWeapon");
                if (pick == null) { continue; }
                if (prefab.Tags.Contains("mobilecontainer".ToIdentifier())) { opened++; }
                else { whole.Add(prefab.Identifier.Value); }
            }
            Log($"攜帶：可以帶在身上的容器 {opened + whole.Count} 種，收納看得到裡面 {opened} 種（mobilecontainer），其他放在背包格裡時整個收回（穿在身上、有口袋的衣服另外算）：{string.Join("、", whole.Take(12))}{(whole.Count > 12 ? "…" : "")}");
        }
    }
}
