using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What tidying leaves on a bot, and why: its loadout, kit, job items, a spare tank, the medic's medicine, what a player
    /// gave it. 2.20.7: each source says why (<see cref="KeptWhy"/>: cwp_carry, the ledger's verdict); this is the fallback
    /// while the features move to claims on the carry ledger (<see cref="CarryLedger"/>).
    /// </summary>
    internal static partial class Tidy
    {
        /// <summary>A gift from a player, marked on the item so it holds across rounds (the campaign keeps the bot's inventory).</summary>
        private static readonly Identifier GivenTag = "cwpgiven".ToIdentifier();
        /// <summary>A gift given once more after the bot had changed it for something better (2.26.2): an order, it stays on.</summary>
        private static readonly Identifier OrderedTag = "cwpgivenagain".ToIdentifier();

        /// <summary>Part of the bot's own loadout (a carry/wear entry, a job item) or kept weapons (&lt;Arm keep&gt;).</summary>
        internal static bool IsLoadout(Character character, Item item)
        {
            var profile = Config.GetProfile(character);
            if (profile == null || item == null) { return false; }
            if (profile.Arm?.Keep == true && Weapons.IsWeapon(item)) { return true; }
            if (Loadout.CarryFor(character, profile).Any(e => e.Matches(item)) || profile.Wear.Any(e => e.Matches(item))) { return true; }
            var job = character.Info?.Job;
            return job != null && !GunRuled(character, item) && job.Prefab.GetJobItems(job.Variant, _ => true).Any(j => j.ItemIdentifier == item.Prefab.Identifier);
        }

        /// <summary>
        /// 2.26.2: a pistol, on a bot that keeps one everyday gun: the one its job started it with is judged like any other (a captain
        /// kept both). Not a job's stun gun or harpoon gun: nobody would hand it out again.
        /// </summary>
        private static bool GunRuled(Character character, Item item) => Weapons.Get(item) is { IsWeapon: true, Tier: WeaponTier.Sidearm } && Sidearm.ArmOf(character) != null;

        /// <summary>A player put it on this bot (this round, or marked from an earlier one).</summary>
        internal static bool IsGiven(Item item, Character character) =>
            item != null && ((given.TryGetValue(item, out var to) && to == character) || (item.HasTag(GivenTag) && item.GetRootInventoryOwner() == character));

        /// <summary>A gift the player insists on (<see cref="OrderedTag"/>): the everyday changes of clothes and bags leave it on too.</summary>
        internal static bool IsOrdered(Item item, Character character) => IsGiven(item, character) && item.HasTag(OrderedTag);

        /// <summary>A player put the item on <paramref name="bot"/> (a slot or a bag): kept, and marked on the item; <paramref name="order"/>: once more (<see cref="IsOrdered"/>).</summary>
        internal static void Give(Item item, Character bot, bool order = false)
        {
            if (item == null || bot == null) { return; }
            given[item] = bot;
            if (!item.HasTag(GivenTag)) { item.AddTag(GivenTag); }
            if (order && !item.HasTag(OrderedTag)) { item.AddTag(OrderedTag); }
        }

        /// <summary>The item left the bot it was given to (stored, or taken by someone else): no longer a gift.</summary>
        internal static void Ungive(Item item)
        {
            if (item == null) { return; }
            given.Remove(item);
            if (item.HasTag(GivenTag)) { item.RemoveTag(GivenTag); }
            if (item.HasTag(OrderedTag)) { item.RemoveTag(OrderedTag); }
        }

        /// <summary>What the bot is meant to carry (its loadout, kit, job items, a spare tank...): what tidying leaves on it.</summary>
        internal static HashSet<Item> KeptFor(Character character) => new HashSet<Item>(KeptWhy(character).Keys);

        /// <summary>The same as <see cref="KeptFor"/>, with the reason each item is kept (in words).</summary>
        internal static Dictionary<Item, string> KeptWhy(Character character) => KeptWhy(character, full: false);

        private static Dictionary<Item, string> KeptWhy(Character character, bool full)
        {
            var profile = Config.GetProfile(character);
            if (profile == null || character.Inventory is not CharacterInventory inv || character.AIController is not HumanAIController ai) { return new Dictionary<Item, string>(); }
            return Kept(character, profile, Loadout.CarryFor(character, profile), ai, inv, full);
        }

        private static Dictionary<Item, string> Kept(Character character, Profile profile, IReadOnlyList<CarryEntry> carryList, HumanAIController ai, CharacterInventory inv, bool full)
        {
            var all = inv.FindAllItems(recursive: true);
            var kept = new Dictionary<Item, string>();
            void Keep(Item it, string why)
            {
                if (!kept.ContainsKey(it)) { kept[it] = why; }
            }

            // Items packed away (bag, kit, loaded in a tool) count first, so the loose ones are the spares.
            void Quota(Func<Item, bool> match, int count, string why, Func<Item, float> score = null, bool scoreFirst = false)
            {
                if (count <= 0) { return; }
                foreach (var it in all.Where(match).OrderByDescending(i => scoreFirst ? score(i) : 0f).ThenBy(i => i.ParentInventory == inv ? 1 : 0)
                    .ThenByDescending(i => score?.Invoke(i) ?? 0f).Take(count))
                {
                    Keep(it, why);
                }
            }

            foreach (var entry in carryList.Concat(profile.Carry).Distinct())
            {
                // Repair tools: the fastest (or the one that is two in one) wherever it is.
                Quota(entry.Matches, entry.Count, $"配裝：{entry.Label}", i => Loadout.ScoreItem(entry, i, character), Toolkit.IsFor(entry) || entry.ReferenceWork != 0f);
            }
            foreach (var entry in profile.Wear)
            {
                var worn = inv.GetItemInLimbSlot(entry.Slot);
                if (!Loadout.WearDone(character, entry, worn)) { Quota(i => entry.Matches(i) && entry.FitsSlot(i), 1, $"穿戴：{entry.Label}", i => Loadout.ScoreItem(entry, i)); }
            }
            // 2.26.2: a spare lies in a slot or a bag. The battery in the lamp on a gun was taken for the baton's spare, and the gun stayed for it.
            var bags = Pockets.Bags(character, inv);
            bool Spare(Item it) => it.ParentInventory == inv || bags.Any(b => b.Inventory == it.ParentInventory);
            // One spare fill besides what is loaded in the tools.
            foreach (var entry in profile.Carry.Cast<GearEntry>().Concat(profile.Wear).Where(e => e.Fill.Length > 0))
            {
                Quota(i => entry.IsFill(i) && Spare(i) && i.ConditionPercentage >= SpentBelow, 1, $"備用填充：{entry.Label}", i => i.ConditionPercentage);
            }
            var job = character.Info?.Job;
            if (job != null)
            {
                // The rounds of a job's pistol go with it.
                var orphans = new HashSet<ItemPrefab>(Armory.RoundsLeftOver(character, null).Select(r => r.Prefab));
                foreach (var jobItem in job.Prefab.GetJobItems(job.Variant, _ => true))
                {
                    var id = jobItem.ItemIdentifier;
                    // The wrench it started with, while it carries something that does its job: back to a cabinet.
                    Quota(i => i.Prefab.Identifier == id && !GunRuled(character, i) && !orphans.Contains(i.Prefab) && !Toolkit.Replaced(i, kept.Keys), Math.Max(1, jobItem.Amount), "職業物品");
                }
            }
            // 2.21.1 (D-03, <StationFixes stowfire>): one working extinguisher while the bot still fights a fire (Tidy.Fire.cs).
            KeepForFire(character, all, kept);
            // The medic's assorted medicine, unless the room is needed for a restock.
            if (!full && (job?.Prefab.Identifier == MedicJob || character == WorldState.ActingMedic))
            {
                Quota(i => i.HasTag(MedicalTag), int.MaxValue, "醫官的藥");
            }
            // One spare tank: a good one (half full or more), the fullest; a spent one is junk for tidying to take to a shelf.
            Quota(i => i.HasTag(Tags.OxygenSource) && Spare(i) && !DivingGear.IsDivingGear(i.Container) && i.ConditionPercentage >= 50f, 1, "備用氧氣瓶", i => i.ConditionPercentage);

            // The guns that stay on it, with their spare rounds (2.26.2: one rule, Domain/Gear/GunRules.cs).
            Armory.KeepGuns(character, all, kept);
            var weapons = profile.Arm?.Keep == true ? all.Where(Weapons.IsWeapon).ToList() : new List<Item>();
            foreach (var it in all)
            {
                // Haul brought back by an escort is the escort's to stow (even if the player handed it over out there).
                if (Escort.IsHaul(it, character)) { continue; }
                string why =
                    DivingGear.IsDivingGear(it) ? "潛水裝" :
                    it.IgnoreByAI(character) ? "原版不碰" :
                    ai.unequippedItems.Contains(it) ? "原版換手（等著拿回手上）" :
                    it.AllowedSlots.Any(s => s == InvSlotType.Card || s == InvSlotType.Headset || s == InvSlotType.Bag) ? "ID 卡、耳機或背包" :
                    Armory.IsIssued(it) ? "登艦配發（之後歸還）" :
                    IsGiven(it, character) ? "玩家給的" :
                    Teamwork.Delivered(it, character) ? "交接（幾分鐘內）" :
                    Precious.HasHome(it) ? "珍貴工具（危機後放回原處）" :
                    Escort.IsKit(it, character) ? "陪同裝備" :
                    weapons.Contains(it) ? "<Arm keep> 的武器" :
                    weapons.Any(w => Weapons.IsAmmoFor(it, Weapons.Get(w))) ? "<Arm keep> 的彈藥" : null;
                if (why != null) { Keep(it, why); }
            }
            return kept;
        }
    }
}
