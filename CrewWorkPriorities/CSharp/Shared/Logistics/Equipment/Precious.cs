using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Precious tools and consumables (foam sprayer and its canisters, foam grenades): managed bots leave them alone
    /// unless damage control is in a crisis, so small repairs don't burn them. Asked for by name (a profile's Carry,
    /// a refuel with exactly that canister, the foam grenade job) they are always allowed. After a crisis the ones
    /// taken from a container go back: 2.20.7 to their home by the storage plan (<see cref="Storage.HomeFor"/>), else to the
    /// container they came from; while they wait for that they are claimed on the carry ledger (tidying leaves them).
    /// </summary>
    internal static partial class Precious
    {
        internal static Module Register() => new Module("珍貴工具")
        {
            Sections = new[] { new SettingsSection("Precious", Settings.Load) { Merged = true } },
            Patches = p =>
            {
                // Precious tools: only in a crisis, and never an empty one.
                p.Patch(typeof(AIObjectiveGetItem), "CheckItem", typeof(Precious), postfix: nameof(CheckItemPostfix));
                p.Patch(typeof(AIObjectiveFixLeak), "Act", typeof(Precious), transpiler: nameof(FixLeakActTranspiler));
            }
        };

        /// <summary>&lt;Precious&gt; (all of them together): tools and consumables managed bots only take in a crisis.</summary>
        internal static class Settings
        {
            public static Identifier[] Items = Array.Empty<Identifier>();
            /// <summary>What the shipped list names of other mods (EK Mods' foam sprayer and its canisters).</summary>
            private static readonly Identifier[] OtherMods = { "ekutility_metalfoam_gun".ToIdentifier(), "ekutility_metalfoam_tank".ToIdentifier() };

            public static void Load(SectionReader r)
            {
                r.Known("items");
                var items = r.All.SelectMany(p => Config.SplitIds(p.Attribute("items")?.Value)).Distinct().ToArray();
                // A name the shipped list has for another mod is no typing mistake: said to everybody without that mod at every start (2.26.1).
                Config.WarnUnknownItems(items.Except(OtherMods), "Precious", "Precious", r.Warnings);
                Items = items;
                ClearCache();
            }
        }

        /// <summary>Seconds after the crisis ends before the bots put the precious items back.</summary>
        public const double ReturnDelay = 30.0;
        private const int MaxReturnAttempts = 3;
        private const double ReturnRetry = 20.0;

        private sealed class Home
        {
            public ItemContainer Container;
            public ItemContainer Destination;
            public Character Bot;
            public AIObjective Objective;
            public int Attempts;
            public double NextTry;
        }

        private static readonly Dictionary<ItemPrefab, bool> prefabs = new Dictionary<ItemPrefab, bool>();
        /// <summary>Where each precious item was stored when the crisis began.</summary>
        private static Dictionary<Item, Home> homes => Mine.homes;

        internal static bool HasHome(Item item) => homes.ContainsKey(item);
        private static ref bool wasCrisis => ref Mine.wasCrisis;

        /// <summary>Managed bots may use precious items now.</summary>
        public static bool Allowed => DamageControl.Level >= 2;

        public static void ClearCache() => prefabs.Clear();

        public static bool IsPrecious(Item item) => IsProtectedType(item?.Prefab);

        internal static bool IsProtectedType(ItemPrefab prefab)
        {
            if (prefab == null || Settings.Items.Length == 0) { return false; }
            if (!prefabs.TryGetValue(prefab, out bool precious))
            {
                precious = Settings.Items.Any(id => prefab.Identifier == id || prefab.Tags.Contains(id));
                prefabs[prefab] = precious;
            }
            return precious;
        }

        /// <summary>A container item (the foam sprayer) with something usable inside; other items always count.</summary>
        public static bool HasFuel(Item item)
        {
            var inventory = item.OwnInventory;
            if (inventory == null) { return true; }
            foreach (var contained in inventory.AllItems)
            {
                if (contained.Condition > 0f) { return true; }
            }
            return false;
        }

        private static bool Applies(Character character) =>
            Config.Enabled && Settings.Items.Length > 0 && Config.IsManagedBot(character) && Config.GetProfile(character) != null;

        /// <summary>
        /// Postfix on AIObjectiveGetItem.CheckItem: a managed bot fetching something by tag (welding equipment, fuel)
        /// skips precious items outside a crisis, and an empty precious tool always (it would only send the bot off
        /// looking for a canister).
        /// </summary>
        public static void CheckItemPostfix(AIObjectiveGetItem __instance, Item __0, ref bool __result)
        {
            try
            {
                if (!__result || !IsPrecious(__0) || !Applies(__instance.character)) { return; }
                // Asked for that very item (cleanup, putting it back) or by its identifier.
                if (__instance.originalTarget != null) { return; }
                if (__instance.IdentifiersOrTags != null && __instance.IdentifiersOrTags.Contains(__0.Prefab.Identifier)) { return; }
                if (!Allowed || !HasFuel(__0)) { __result = false; }
            }
            catch (Exception e) { ModLog.Error("Precious.CheckItem", e); }
        }

        /// <summary>
        /// Replaces the inventory lookup in AIObjectiveFixLeak.Act (runs every frame while sealing): outside a crisis a
        /// managed bot welds with a regular tool (null = vanilla fetches one); in a crisis it prefers a loaded precious
        /// one it already carries, and an empty one counts as no tool rather than sending it off to look for a canister.
        /// </summary>
        public static Item FindLeakTool(Inventory inventory, Identifier tag, bool recursive)
        {
            if (inventory == null) { return null; }
            var tool = inventory.FindItemByTag(tag, recursive);
            if (Settings.Items.Length == 0) { return tool; }
            try
            {
                bool allowed = Allowed;
                if (!allowed && (tool == null || !IsPrecious(tool))) { return tool; }
                if (inventory.Owner is not Character owner || !Applies(owner)) { return tool; }
                if (!allowed) { return Search(inventory, tag, recursive, precious: false); }
                if (tool != null && IsPrecious(tool) && HasFuel(tool)) { return tool; }
                var loaded = Search(inventory, tag, recursive, precious: true);
                if (loaded != null) { return loaded; }
                return tool != null && IsPrecious(tool) ? Search(inventory, tag, recursive, precious: false) : tool;
            }
            catch (Exception e)
            {
                ModLog.Error("Precious.FindLeakTool", e);
                return tool;
            }
        }

        private static Item Search(Inventory inventory, Identifier tag, bool recursive, bool precious)
        {
            foreach (var item in inventory.AllItems)
            {
                if (item.HasTag(tag) && IsPrecious(item) == precious && (!precious || HasFuel(item))) { return item; }
                if (recursive && item.OwnInventory != null)
                {
                    var inner = Search(item.OwnInventory, tag, recursive, precious);
                    if (inner != null) { return inner; }
                }
            }
            return null;
        }

        public static IEnumerable<CodeInstruction> FixLeakActTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var find = AccessTools.Method(typeof(Inventory), nameof(Inventory.FindItemByTag), new[] { typeof(Identifier), typeof(bool) });
            var replacement = AccessTools.Method(typeof(Precious), nameof(FindLeakTool));
            int replaced = 0;
            foreach (var instruction in instructions)
            {
                if (find != null && instruction.Calls(find))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                    replaced++;
                }
                yield return instruction;
            }
            if (replaced == 0)
            {
                Log.Line("[CWP] 找不到 FixLeak 的工具查找，珍貴工具限制只對取用生效（遊戲版本不同？）", Color.Orange);
            }
        }

        /// <summary>Called once per second from <see cref="DamageControl.Refresh"/>.</summary>
        public static void Update()
        {
            if (!Config.IsAuthority || Settings.Items.Length == 0) { return; }
            bool crisis = Allowed;
            if (crisis && !wasCrisis) { RecordHomes(); }
            wasCrisis = crisis;
            ClaimCarried();
            CheckReturns(crisis);
            if (homes.Count == 0 || crisis || GameClock.Now - DamageControl.CrisisEnded < ReturnDelay) { return; }
            ReturnItems(GameClock.Now);
        }

        /// <summary>Remembers the container every stored precious item sits in.</summary>
        private static void RecordHomes()
        {
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !IsPrecious(item) || homes.ContainsKey(item) || !HomeScope.IsHome(item.Submarine)) { continue; }
                var container = item.Container;
                if (container == null || IsPrecious(container) || item.GetRootInventoryOwner() is Character) { continue; }
                if ((item.ParentInventory as ItemInventory)?.Container is ItemContainer itemContainer) { homes[item] = new Home { Container = itemContainer }; }
            }
        }

        /// <summary>A precious item with a recorded home that a managed bot carries is claimed for the return (once per item and bot).</summary>
        private static void ClaimCarried()
        {
            foreach (var item in homes.Keys)
            {
                if (item.Removed || item.GetRootInventoryOwner() is not Character bot || !Config.IsManagedBot(bot) || CarryLedger.HasClaim(bot, item, "珍貴工具")) { continue; }
                var it = item;
                CarryLedger.Claim(bot, it, "珍貴工具", "危機後放回原處", () => homes.ContainsKey(it));
            }
        }

        private static bool Busy(Character bot, Item item, double now) =>
            Pockets.Reassigned(bot, item) || CarryLedger.EntryOf(item, bot)?.Claims.Exists(c => c.Owner != "珍貴工具" && c.Live(now)) == true;

        /// <summary>Abandon only this return. A handover or renewed crisis is not a failed path to the cabinet.</summary>
        private static void CheckReturns(bool crisis)
        {
            foreach (var pair in homes)
            {
                var h = pair.Value;
                if (h.Objective == null) { continue; }
                var item = pair.Key;
                if (Executor.Delivered(item, h.Destination) && !Storage.InTransit(h.Destination.Item)) { continue; }
                if (!crisis && !item.Removed && Config.IsManagedBot(h.Bot) && item.GetRootInventoryOwner() == h.Bot &&
                    h.Destination?.Item != null && !h.Destination.Item.Removed && !Storage.InTransit(h.Destination.Item) &&
                    HomeScope.MayStore(item, h.Destination.Item) && !Busy(h.Bot, item, GameClock.Now)) { continue; }
                if (!h.Objective.IsCompleted && !h.Objective.Abandon) { h.Objective.Abandon = true; }
                h.Objective = null;
                h.Destination = null;
                h.NextTry = GameClock.Now + ReturnRetry;
            }
        }

        private static void ReturnItems(double now)
        {
            foreach (var pair in homes.ToList())
            {
                var item = pair.Key;
                var home = pair.Value;
                if (item.Removed || home.Container?.Item == null || home.Container.Item.Removed)
                {
                    homes.Remove(item);
                    continue;
                }
                // Stored elsewhere, dropped, loaded into a precious tool (it goes back with the tool), or with someone
                // who isn't ours to manage (a player).
                if (item.GetRootInventoryOwner() is not Character bot || !Config.IsManagedBot(bot) || Config.GetProfile(bot) == null ||
                    (item.Container != null && IsPrecious(item.Container)))
                {
                    if (home.Objective != null && Executor.Delivered(item, home.Destination) && !Storage.InTransit(home.Destination.Item))
                    {
                        Log.Line($"[CWP] {home.Bot?.Name} 把 {item.Name} 放回 {item.Container.Name} @ {Storage.HullName(item.Container.CurrentHull)}", Color.LightGreen);
                    }
                    homes.Remove(item);
                    continue;
                }
                // Kept on purpose: the profile carries it.
                if (Config.GetProfile(bot).Carry.Any(c => c.IsListed(item)) || Config.GetProfile(bot).Wear.Any(w => w.IsListed(item)))
                {
                    homes.Remove(item);
                    continue;
                }
                if (bot.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                if (home.Objective != null)
                {
                    if (home.Bot == bot && manager.Objectives.Contains(home.Objective)) { continue; }
                    home.Objective = null;
                    if (++home.Attempts >= MaxReturnAttempts)
                    {
                        homes.Remove(item);
                        Log.Line($"[CWP] {bot.Name} 無法把 {item.Name} 放回櫃子，留在身上（之後收納再收）", Color.Orange);
                        continue;
                    }
                    home.NextTry = now + ReturnRetry;
                }
                if (now < home.NextTry || !WorldState.IsAvailable(bot) || Escort.HasActiveOrders(manager) || Busy(bot, item, now)) { continue; }
                if (Executor.Trips.Active(manager, out _) != null) { continue; }
                // Its home by the storage plan (the ownership boundary is inside it), else the container it came from, if
                // that is of its own place (its record says so unless it was carried across) and has room.
                var target = Storage.HomeFor(item, bot);
                if (target == null && !Storage.InTransit(home.Container.Item) && HomeScope.MayStore(item, home.Container.Item) && home.Container.Inventory.CanBePut(item)) { target = home.Container; }
                if (target == null)
                {
                    homes.Remove(item);
                    Log.Line($"[CWP] 沒有櫃子放得下 {item.Name}（{Storage.HomeReason(item)}），{bot.Name} 先留在身上（之後收納再收）", Color.Orange);
                    continue;
                }
                var objective = new AIObjectiveContainItem(bot, item, target, manager)
                {
                    RemoveEmpty = false,
                    AllowToFindDivingGear = false
                };
                if (!Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Return, $"{item.Name}→{target.Item.Name}", Armory.Settings.ReturnPriority, Cond.None))) { continue; }
                home.Destination = target;
                home.Objective = objective;
                home.Bot = bot;
            }
        }

        public static string Summary() =>
            Settings.Items.Length == 0 ? "珍貴工具：未設定" :
            $"珍貴工具：{(Allowed ? "危急中可用" : "保留")}（{string.Join(",", Settings.Items)}）｜待歸位 {homes.Count(h => h.Key.GetRootInventoryOwner() is Character)}";
    }
}
