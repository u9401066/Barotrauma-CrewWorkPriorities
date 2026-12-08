using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// In peace a bot puts away stray items in its backpack slots (left over from interrupted jobs), one stack per
    /// trip, into a cabinet of the item's zone (<see cref="Storage"/>). Kept: its loadout (carry counts, fills, wear), job items,
    /// medicine for the medic, diving gear and one spare tank, ID card/headset, issued or kept weapons, and anything
    /// a player handed over. When full slots block a restock, it tidies sooner and the medic's extra medicine counts too.
    /// </summary>
    internal static class Tidy
    {
        internal static Module Register() => new Module("順手整理")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("Tidy", Settings.Load) },
            // Items a player drags into a bot's inventory are kept.
            Patches = p => p.Patch(typeof(CharacterInventory), nameof(CharacterInventory.TryPutItem), typeof(Tidy), postfix: nameof(GivenPostfix),
                args: new[] { typeof(Item), typeof(int), typeof(bool), typeof(bool), typeof(Character), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) })
        };

        /// <summary>&lt;Tidy&gt;: in peace, bots put away stray items in their backpack slots; sooner when that blocks a restock.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float Priority = 20f;
            public static float FullPriority = 45f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Priority = r.Priority("priority", 20f);
                FullPriority = r.Float("fullpriority", 45f, Priority, Config.TopPriority);
            }
        }

        private const double ScanInterval = 10.0;
        /// <summary>A tank or cell below this (%) is spent: never the kept spare, and tidied out of a bag.</summary>
        private const float SpentBelow = 50f;
        private const double FailCooldown = 600.0;
        private const double FullNoteInterval = 600.0;

        private static readonly Identifier MedicJob = "medicaldoctor".ToIdentifier();
        private static readonly Identifier MedicalTag = "medical".ToIdentifier();

        private sealed class State
        {
            public double NextScan;
            public AIObjectiveCleanupItem Objective;
            public double FullNoted = double.NegativeInfinity;
            public readonly Dictionary<Item, double> Ignored = new Dictionary<Item, double>();
        }

        private static readonly Dictionary<Character, State> states = new Dictionary<Character, State>();
        /// <summary>Items a player put into a bot's inventory, and which bot.</summary>
        private static readonly Dictionary<Item, Character> given = new Dictionary<Item, Character>();

        public static void Reset()
        {
            states.Clear();
            given.Clear();
        }

        internal static bool IsGiven(Item item, Character character) => item != null && given.TryGetValue(item, out var to) && to == character;

        /// <summary>A player dragged an item into a bot's inventory: the bot keeps it.</summary>
        public static void GivenPostfix(CharacterInventory __instance, Item item, Character user, bool __result)
        {
            try
            {
                if (!__result || item == null || user == null || user.IsBot) { return; }
                if (__instance.Owner is not Character owner || owner == user || !owner.IsBot) { return; }
                given[item] = owner;
            }
            catch (Exception e) { DebugConsole.NewMessage($"[CWP] Tidy.GivenPostfix 錯誤：{e.Message}", Color.Red); }
        }

        private static State Get(Character character)
        {
            if (!states.TryGetValue(character, out var state))
            {
                state = new State();
                states[character] = state;
            }
            return state;
        }

        /// <summary>A free backpack slot, or a carried stack of the entry with room for one more.</summary>
        internal static bool HasRoom(Character character, GearEntry entry)
        {
            var inv = character.Inventory;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] != InvSlotType.Any) { continue; }
                var item = inv.GetItemAt(i);
                if (item == null) { return true; }
                if (entry.Matches(item) && inv.HowManyCanBePut(item.Prefab, i, null) > 0) { return true; }
            }
            return false;
        }

        private static int FreeSlots(CharacterInventory inv)
        {
            int free = 0;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null) { free++; }
            }
            return free;
        }

        /// <summary>Logs the outcome of a finished trip; an item that couldn't be put away is left for a while.</summary>
        internal static void Settle(AIObjectiveManager manager, Character character, double now)
        {
            if (!states.TryGetValue(character, out var state) || state.Objective == null || manager.Objectives.Contains(state.Objective)) { return; }
            var item = state.Objective.item;
            state.Objective = null;
            if (item == null || item.Removed) { return; }
            if (item.GetRootInventoryOwner() != character)
            {
                string where = item.Container != null ? $"放進 {item.Container.Name}" : "放下";
                DebugConsole.NewMessage($"[CWP] {character.Name} 收好身上的雜物 {item.Name} → {where}（背包空位 {FreeSlots(character.Inventory)}）", Color.LightGreen);
                Speech.Say(character, Talk.Chatter, Topic.Tidy, item.Container != null ? $"把{item.Name}收進{item.Container.Name}。" : $"把用不到的{item.Name}放下。", "cwptidy", 120f);
                return;
            }
            // Interrupted by a crisis or combat: not a failure.
            if (!WorldState.Holds(Cond.Peace) || DamageControl.Active) { return; }
            state.Ignored[item] = now + FailCooldown;
            DebugConsole.NewMessage($"[CWP] {character.Name} 收不好 {item.Name}（找不到能放的櫃子）→ 10 分鐘內不再試", Color.Orange);
        }

        /// <summary>
        /// Starts a trip to put one stray stack away. <paramref name="full"/>: a restock waits for the room
        /// (no scan interval; the medic's spare medicine may go too). <paramref name="nothing"/>: nothing to put away.
        /// </summary>
        internal static bool TryStart(AIObjectiveManager manager, Character character, Profile profile, IReadOnlyList<CarryEntry> carryList,
            float priority, float above, bool full, double now, out bool nothing)
        {
            nothing = false;
            if (!Settings.Enabled || priority <= above || !WorldState.Holds(Cond.Peace) || DamageControl.Active) { return false; }
            if (!WorldState.HasHands(character, both: true) || character.IsIncapacitated || character.AIController is not HumanAIController ai) { return false; }
            if (character.Inventory is not CharacterInventory inv) { return false; }
            // Getting ready to go out (or out with the player): what it packed (spare tanks, ammo, medicine) is the point.
            if (DivingGear.OrderKeepsGear(manager)) { return false; }
            var state = Get(character);
            if (state.Objective != null) { return false; }
            if (!full)
            {
                if (now < state.NextScan) { return false; }
                state.NextScan = now + ScanInterval;
            }
            // Never in the middle of carrying things around (loading ammo, cleaning up) or of more important work.
            var current = manager.CurrentObjective;
            if (current != null && current is not AIObjectiveIdle &&
                (current.Priority >= priority || current is AIObjectiveLoadItems || current is AIObjectiveCleanupItems || current is AIObjectiveCleanupItem))
            {
                return false;
            }
            // The other home place's things wait for the carry-back (Ownership): no cabinet here may take them.
            var here = HomeScope.PlaceOf(character.Submarine);
            var item = Junk(character, profile, carryList, ai, inv, full).FirstOrDefault(i => !(state.Ignored.TryGetValue(i, out double until) && now < until) &&
                HomeScope.MayStore(HomeScope.Origin(i, quiet: true), here));
            if (item == null)
            {
                nothing = true;
                return false;
            }
            state.Objective = new AIObjectiveCleanupItem(item, character, manager);
            Managed.Add(manager, state.Objective, new ManagedInfo(GearKind.Stow, item.Name, priority, Cond.Peace));
            return true;
        }

        /// <summary>A restock skipped for lack of room (at most every 10 minutes per bot).</summary>
        internal static void NoteFull(Character character, GearEntry entry, double now)
        {
            var state = Get(character);
            if (now < state.FullNoted + FullNoteInterval) { return; }
            state.FullNoted = now;
            DebugConsole.NewMessage($"[CWP] {character.Name} 背包滿了，先不去拿 {entry.Key}（身上的東西都用得到）", Color.Orange);
            Speech.Say(character, Talk.Chatter, Topic.Tidy, $"背包滿了，{entry.Label}先不拿。", "cwpbagfull", 600f);
        }

        /// <summary>Backpack-slot stacks with nothing kept in them (or inside them).</summary>
        private static List<Item> Junk(Character character, Profile profile, IReadOnlyList<CarryEntry> carryList, HumanAIController ai, CharacterInventory inv, bool full)
        {
            var kept = Kept(character, profile, carryList, ai, inv, full);
            bool Holds(Item it) => kept.Contains(it) || (it.OwnInventory != null && it.OwnInventory.FindAllItems(kept.Contains, recursive: true).Count > 0);
            var junk = new List<Item>();
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] != InvSlotType.Any) { continue; }
                var stack = inv.GetItemsAt(i).ToList();
                if (stack.Count == 0 || stack.Any(Holds)) { continue; }
                junk.Add(stack[0]);
            }
            // In its bags only spent tanks and cells (a swap trades the spent one into the bag): to a shelf or dock, and
            // the wrench or screwdriver a tool it now carries does the job of (not one a player handed it).
            // Nothing else in a bag is touched (a player may have put it there).
            foreach (var bag in Pockets.Bags(character, inv))
            {
                foreach (var item in bag.Inventory.AllItems)
                {
                    if (Holds(item)) { continue; }
                    if ((Storage.IsRefillable(item, out _) && item.ConditionPercentage < SpentBelow) || Toolkit.Replaced(item, kept) || IsStrayAmmo(character, item)) { junk.Add(item); }
                }
            }
            return junk;
        }

        /// <summary>
        /// Hand-weapon ammo that fits none of the guns the bot carries: left in a bag from a gun it gave back or swapped
        /// (in play an escort kept harpoons in its belt after its harpoon gun went back to the cabinet).
        /// </summary>
        private static bool IsStrayAmmo(Character character, Item item)
        {
            if (ItemCatalog.Of(item) is not ItemFacts facts || !facts.AmmoFor.Any(p => Weapons.Get(p)?.IsWeapon == true)) { return false; }
            var guns = character.Inventory.FindAllItems(i => Weapons.Get(i.Prefab)?.IsWeapon == true, recursive: true);
            return !guns.Any(g => Weapons.IsAmmoFor(item, Weapons.Get(g.Prefab)));
        }

        /// <summary>Part of the bot's own loadout (a carry/wear entry, a job item) or kept weapons (&lt;Arm keep&gt;).</summary>
        internal static bool IsLoadout(Character character, Item item)
        {
            var profile = Config.GetProfile(character);
            if (profile == null || item == null) { return false; }
            if (profile.Arm?.Keep == true && Weapons.IsWeapon(item)) { return true; }
            if (Loadout.CarryFor(character, profile).Any(e => e.Matches(item)) || profile.Wear.Any(e => e.Matches(item))) { return true; }
            var job = character.Info?.Job;
            return job != null && job.Prefab.GetJobItems(job.Variant, _ => true).Any(j => j.ItemIdentifier == item.Prefab.Identifier);
        }

        /// <summary>What the bot is meant to carry (its loadout, kit, job items, a spare tank...): what tidying leaves on it.</summary>
        internal static HashSet<Item> KeptFor(Character character)
        {
            var profile = Config.GetProfile(character);
            if (profile == null || character.Inventory is not CharacterInventory inv || character.AIController is not HumanAIController ai) { return new HashSet<Item>(); }
            return Kept(character, profile, Loadout.CarryFor(character, profile), ai, inv, full: false);
        }

        private static HashSet<Item> Kept(Character character, Profile profile, IReadOnlyList<CarryEntry> carryList, HumanAIController ai, CharacterInventory inv, bool full)
        {
            var all = inv.FindAllItems(recursive: true);
            var kept = new HashSet<Item>();

            // Items packed away (bag, kit, loaded in a tool) count first, so the loose ones are the spares.
            void Quota(Func<Item, bool> match, int count, Func<Item, float> score = null, bool scoreFirst = false)
            {
                if (count <= 0) { return; }
                foreach (var it in all.Where(match).OrderByDescending(i => scoreFirst ? score(i) : 0f).ThenBy(i => i.ParentInventory == inv ? 1 : 0)
                    .ThenByDescending(i => score?.Invoke(i) ?? 0f).Take(count))
                {
                    kept.Add(it);
                }
            }

            foreach (var entry in carryList.Concat(profile.Carry).Distinct())
            {
                // Repair tools: the fastest (or the one that is two in one) wherever it is.
                Quota(entry.Matches, entry.Count, i => Loadout.ScoreItem(entry, i, character), Toolkit.IsFor(entry));
            }
            foreach (var entry in profile.Wear)
            {
                var worn = inv.GetItemInLimbSlot(entry.Slot);
                if (worn == null || !entry.Matches(worn)) { Quota(i => entry.Matches(i) && entry.FitsSlot(i), 1, i => Loadout.ScoreItem(entry, i)); }
            }
            // One spare fill besides what is loaded in the tools.
            foreach (var entry in profile.Carry.Cast<GearEntry>().Concat(profile.Wear).Where(e => e.Fill.Length > 0))
            {
                Quota(i => entry.IsFill(i) && !(i.Container != null && entry.Matches(i.Container)) && i.ConditionPercentage >= SpentBelow, 1, i => i.ConditionPercentage);
            }
            var job = character.Info?.Job;
            if (job != null)
            {
                foreach (var jobItem in job.Prefab.GetJobItems(job.Variant, _ => true))
                {
                    var id = jobItem.ItemIdentifier;
                    // The wrench it started with, while it carries something that does its job: back to a cabinet.
                    Quota(i => i.Prefab.Identifier == id && !Toolkit.Replaced(i, kept), Math.Max(1, jobItem.Amount));
                }
            }
            // The medic's assorted medicine, unless the room is needed for a restock.
            if (!full && (job?.Prefab.Identifier == MedicJob || character == WorldState.ActingMedic))
            {
                Quota(i => i.HasTag(MedicalTag), int.MaxValue);
            }
            // One spare tank: a good one (half full or more), the fullest; a spent one is junk for tidying to take to a shelf.
            Quota(i => i.HasTag(Tags.OxygenSource) && !DivingGear.IsDivingGear(i.Container) && i.ConditionPercentage >= 50f, 1, i => i.ConditionPercentage);

            // The sidearm every armed profile keeps on it, with a spare stack.
            Sidearm.AddKept(character, all, kept);
            var weapons = profile.Arm?.Keep == true ? all.Where(Weapons.IsWeapon).ToList() : new List<Item>();
            foreach (var it in all)
            {
                // Haul brought back by an escort is the escort's to stow (even if the player handed it over out there).
                if (Escort.IsHaul(it, character)) { continue; }
                if (DivingGear.IsDivingGear(it) || it.IgnoreByAI(character) || ai.unequippedItems.Contains(it) ||
                    it.AllowedSlots.Any(s => s == InvSlotType.Card || s == InvSlotType.Headset || s == InvSlotType.Bag) ||
                    Armory.IsIssued(it) || IsGiven(it, character) || Teamwork.Delivered(it, character) || Precious.HasHome(it) || Escort.IsKit(it, character) ||
                    weapons.Contains(it) || weapons.Any(w => Weapons.IsAmmoFor(it, Weapons.Get(w))))
                {
                    kept.Add(it);
                }
            }
            return kept;
        }
    }
}
