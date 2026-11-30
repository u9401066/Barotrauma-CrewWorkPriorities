using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
namespace CrewWorkPriorities
{
    /// <summary>Aboard: the kit (air, weapon and ammo, cutter, bag, medicine) and the chores while waiting.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        // ---------------------------------------------------------------- aboard: kit and chores

        private Job PickChore(double now, KitNeed missing)
        {
            haul.RemoveWhere(i => i.Removed || i.GetRootInventoryOwner() != character);
            if (haul.Count > 0 && WorldState.Holds(Cond.Peace) && !DamageControl.Active && character.Inventory != null)
            {
                if (stow != null && stowTarget != null && haul.Contains(stowTarget)) { return Job.Unload; }
                var item = haul.FirstOrDefault(i => !(itemCooldown.TryGetValue(i, out double until) && now < until));
                if (item != null)
                {
                    stowTarget = item;
                    return Job.Unload;
                }
            }
            if (missing != null)
            {
                kitNeed = missing;
                return Job.Kit;
            }
            if (MakeSpace(now))
            {
                stowTarget = haul.FirstOrDefault();
                return stowTarget != null ? Job.Unload : Job.None;
            }
            return Job.None;
        }

        /// <summary>The first piece of kit the bot lacks that is aboard and not waiting out a failed trip.</summary>
        private KitNeed NextKit(double now)
        {
            if (job == Job.Kit && kitObjective != null && kitNeed != null) { return kitNeed; }
            if (now < kitCheckUntil) { return cachedNeed; }
            kitCheckUntil = now + KitCheckInterval;
            lastNeeds = BuildNeeds();
            cachedNeed = null;
            foreach (var need in lastNeeds)
            {
                if (need.Have() >= need.Count) { continue; }
                if (kitBackoff.TryGetValue(need.Key, out var backoff) && now < backoff.NextTry) { continue; }
                if (!Aboard(need, now))
                {
                    // Not to be had from a cabinet: whoever isn't using theirs brings it (nothing to do here meanwhile).
                    if (need.Borrow != null && character.CurrentHull != null && RoomFor(need)) { Lending.Request(character, need.Key, need.Label, need.Borrow, now); }
                    continue;
                }
                // No slot for it: vanilla would take it into the hands and drop what's there (the gun), then go back for that.
                if (!RoomFor(need) && !MakeRoom(need))
                {
                    kitBackoff[need.Key] = (now + NoRoomBackoff, backoff.Failures + 1);
                    if (Note($"noroom{need.Key}", now, 600.0))
                    {
                        Escort.Log(character, $"身上沒空位放 {need.Label}（口袋和背包都滿了，也找不到背包）→ 先不帶，有空位再拿", Color.Orange);
                    }
                    continue;
                }
                cachedNeed = need;
                break;
            }
            return cachedNeed;
        }

        /// <summary>Room for the next piece of kit in a backpack slot or a bag (a tank swap or a bag to wear needs none).</summary>
        private bool RoomFor(KitNeed need)
        {
            if (need.Fill != null || need.Wear != null) { return true; }
            var item = need.Specific ?? need.Sample;
            return item == null || Pockets.HasRoomFor(character, item);
        }

        /// <summary>
        /// The kit doesn't fit: first what it is meant to carry goes into its bags, then the stray things in its slots
        /// (not loadout, not kit, not a weapon or diving gear, nothing a player handed over) go back to the cabinets
        /// before it sets out. False if nothing can be freed.
        /// </summary>
        private bool MakeRoom(KitNeed need)
        {
            // Stray things already on their way back to the cabinets: the room comes once they're put away.
            if (haul.Any(i => !i.Removed && i.GetRootInventoryOwner() == character)) { return true; }
            if (Pockets.PackNow(character) > 0 && RoomFor(need)) { return true; }
            if (character.Inventory is not CharacterInventory inv) { return false; }
            var kept = Tidy.KeptFor(character);
            // One spare tank goes along (the fullest); more of them are just weight.
            var spare = inv.FindAllItems(IsSpareTank, recursive: true).OrderByDescending(i => i.ConditionPercentage).FirstOrDefault();
            var clutter = new List<Item>();
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] != InvSlotType.Any) { continue; }
                var item = inv.GetItemAt(i);
                if (item == null || haul.Contains(item) || Tidy.IsGiven(item, character)) { continue; }
                bool surplusTank = item.HasTag(Tags.OxygenSource) && item != spare;
                if (!surplusTank && (kept.Contains(item) || IsKit(item) || Weapons.IsWeapon(item) || DivingGear.IsDivingGear(item) || item.HasTag(Tags.OxygenSource)))
                {
                    continue;
                }
                clutter.Add(item);
            }
            if (clutter.Count == 0) { return false; }
            foreach (var item in clutter) { haul.Add(item); }
            Escort.Log(character, $"身上放不下 {need.Label}：先把 {string.Join("、", clutter.Select(i => i.Name).Distinct())} 收回櫃子");
            return true;
        }

        /// <summary>
        /// An empty bag slot: an assistant who is to carry things home always takes the roomiest bag aboard, the others
        /// when what they have to take doesn't fit in their pockets.
        /// </summary>
        private void AddBagNeed(List<KitNeed> list)
        {
            if (character.Inventory is not CharacterInventory inv || inv.GetItemInLimbSlot(InvSlotType.Bag) != null) { return; }
            if (!(Role == EscortRole.Assist && Escort.Settings.Collect))
            {
                int missing = list.Where(n => n.Fill == null && n.Have() < n.Count).Sum(n => Math.Min(2, (int)Math.Ceiling(n.Count - n.Have())));
                if (Pockets.FreeAnySlots(inv) + Pockets.FreeBagSlots(character) > missing) { return; }
            }
            // The helper's is for ore.
            var bag = Outfit.FindBag(character, Timing.TotalTime, Role == EscortRole.Assist ? Outfit.Ore : null);
            if (bag == null) { return; }
            list.Insert(0, new KitNeed
            {
                Key = "bag",
                Label = $"背包（{bag.Name}）",
                Have = () => inv.GetItemInLimbSlot(InvSlotType.Bag) == bag ? 1f : 0f,
                Has = i => i == inv.GetItemInLimbSlot(InvSlotType.Bag),
                Wear = bag
            });
        }

        private bool Aboard(KitNeed need, double now)
        {
            if (need.Specific != null) { return Armory.IsLoose(need.Specific); }
            if (need.Wear != null) { return !need.Wear.Removed && need.Wear.GetRootInventoryOwner() is not Character; }
            if (aboard.TryGetValue(need.Key, out var cached) && now < cached.Until)
            {
                need.Sample = cached.Sample;
                return cached.Found;
            }
            bool found;
            Item sample = null;
            if (need.Fill != null)
            {
                found = Escort.SpareTank(character, need.FillCondition) != null ||
                    Item.ItemList.Any(i => !i.Removed && !i.Illegitimate && i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= need.FillCondition && ShelfTank(i));
            }
            else
            {
                sample = Item.ItemList.FirstOrDefault(i => !i.Removed && !i.Illegitimate && i.HasIdentifierOrTags(need.Ids) && i.GetRootInventoryOwner() is not Character && need.Source(i));
                found = sample != null;
            }
            need.Sample = sample;
            aboard[need.Key] = (found, now + AboardCacheTime, sample);
            return found;
        }

        private bool ShelfTank(Item i) =>
            TaskSpawner.IsRestockSource(i, character) && i.GetRootInventoryOwner() is not Character &&
            (i.Container == null || i.Container.GetComponent<Pickable>() == null);

        private List<KitNeed> BuildNeeds()
        {
            var list = new List<KitNeed>();
            if (character.Inventory == null) { return list; }
            // Air: a fresh tank in the suit it already wears, and a spare.
            var gear = DivingGear.WornDivingGear(character, out float level);
            if (gear?.GetComponent<ItemContainer>() is ItemContainer suit && level < SuitTankMin)
            {
                list.Add(new KitNeed
                {
                    Key = "suittank",
                    Label = "潛水裝的氧氣瓶",
                    Have = () => DivingGear.WornDivingGear(character, out float l) != null && l >= SuitTankMin ? 1f : 0f,
                    Fill = suit,
                    FillCondition = ShelfTankMin,
                    RemoveOld = i => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage < SuitTankMin
                });
            }
            list.Add(new KitNeed
            {
                Key = "sparetank",
                Label = "備用氧氣瓶",
                Have = () => character.Inventory.FindAllItems(IsSpareTank, recursive: true).Count,
                Has = IsSpareTank,
                Ids = new[] { Tags.OxygenSource },
                Source = i => i.ConditionPercentage >= ShelfTankMin && ShelfTank(i),
                Score = i => i.ConditionPercentage
            });
            // Only one that runs, and only to keep up with one that runs: otherwise it just takes up a slot.
            if (Escort.Settings.Scooter && OutsideLoad.UsesScooter(Charge))
            {
                list.Add(new KitNeed
                {
                    Key = "scooter",
                    Label = "推進器",
                    Have = () => character.Inventory.FindAllItems(i => i.HasTag(Tags.Scooter), recursive: true).Count,
                    Has = i => i.HasTag(Tags.Scooter),
                    Ids = new[] { Tags.Scooter },
                    Source = i => Scooters.Charged(i) && TaskSpawner.IsRestockSource(i, character),
                    Score = i => i.ContainedItems.Max(b => b.ConditionPercentage)
                });
            }
            if (Role == EscortRole.Guard) { AddWeaponNeeds(list); }
            if (Role == EscortRole.Assist && Escort.Settings.Mine && Escort.Settings.Collect) { AddCutterNeeds(list); }
            int n = 0;
            foreach (var (roles, entry) in Escort.Settings.Kit)
            {
                n++;
                if (!roles.Contains(Role)) { continue; }
                var e = entry;
                list.Add(new KitNeed
                {
                    Key = $"carry{n}",
                    Label = e.Label,
                    Count = e.Count,
                    Have = () => TaskSpawner.CountCarried(character, e),
                    Has = e.Matches,
                    Ids = e.SearchIds,
                    Source = i => TaskSpawner.IsRestockSource(i, character),
                    Score = i => TaskSpawner.ScoreItem(e, i)
                });
            }
            AddBagNeed(list);
            return list;
        }

        private bool IsSpareTank(Item i) =>
            i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= SpareTankMin && (i.Container == null || i.Container.HasTag("mobilecontainer".ToIdentifier()));

        /// <summary>A gun that isn't loaded is only worth switching to with this much ammo within reach (one full magazine).</summary>
        private const float MinAmmoToSwitch = 0.5f;

        private void AddWeaponNeeds(List<KitNeed> list)
        {
            Item held = null;
            float heldScore = 0f;
            foreach (var item in character.Inventory.FindAllItems(Weapons.IsWeapon, recursive: true))
            {
                var info = Weapons.Get(item);
                float s = WeaponScore(item, info);
                if (s > heldScore)
                {
                    held = item;
                    heldScore = s;
                }
            }
            // What it already has counts: a usable weapon is only swapped for a clearly better one (a quarter better,
            // at least 5 points), not for every gun that ranks a hair higher.
            bool heldUsable = held != null && heldScore > 0.5f;
            float threshold = heldUsable ? heldScore + Math.Max(5f, 0.25f * Math.Max(1f, Weapons.Get(held).Score)) : heldScore;
            Item best = null;
            float bestScore = threshold;
            foreach (var item in Item.ItemList)
            {
                if (!Armory.IsLoose(item) || Armory.IsIssued(item)) { continue; }
                var info = Weapons.Get(item);
                // Empty with nothing to feed it within reach: not worth taking out.
                float score = WeaponScore(item, info);
                if (score <= bestScore || score <= 0.5f) { continue; }
                if (Armory.IsLocked(item, character) || !character.Inventory.CanBePut(item)) { continue; }
                // An unloaded gun with a few rounds about isn't better than the loaded one it has.
                if (heldUsable && info.Ranged && info.Ammo.Length > 0 && !Armory.IsLoaded(item, character, info) &&
                    Armory.AmmoSupply(info, character) + Armory.SpareAmmo(character, info) < MinAmmoToSwitch)
                {
                    continue;
                }
                best = item;
                bestScore = score;
            }
            if (best != null)
            {
                var weapon = best;
                var replaced = held;
                if (Note($"pick{weapon.ID}", Timing.TotalTime, 600.0))
                {
                    static float Shown(float s) => s >= 1000f ? s - 1000f : s;
                    Escort.Log(character, $"選武器：{weapon.Name}（排名 {Weapons.Get(weapon).Score:0}，{AmmoNote(weapon)}，評分 {Shown(bestScore):0.#}）" +
                        (replaced != null ? $"，取代身上的 {replaced.Name}（{AmmoNote(replaced)}，評分 {Shown(heldScore):0.#}）" : ""));
                }
                list.Add(new KitNeed
                {
                    Key = $"weapon{weapon.ID}",
                    Label = weapon.Name,
                    Have = () => weapon.GetRootInventoryOwner() == character ? 1f : 0f,
                    Has = i => i == weapon,
                    Specific = weapon,
                    Replaces = replaced
                });
            }
            var gun = held;
            if (gun != null)
            {
                var info = Weapons.Get(gun);
                // Keep the gun itself as kit.
                list.Add(new KitNeed { Key = "gun", Label = gun.Name, Have = () => 1f, Has = i => i == gun });
                if (info != null && info.Ammo.Length > 0 && Escort.Settings.Ammo > 0)
                {
                    list.Add(new KitNeed
                    {
                        Key = $"ammo{gun.Prefab.Identifier}",
                        Label = $"{gun.Name} 的彈藥",
                        Count = Escort.Settings.Ammo,
                        Have = () => Armory.SpareAmmo(character, info),
                        // A spent magazine keeps the ammo tag: only ones that still shoot.
                        Has = i => Weapons.IsUsableAmmoFor(i, info),
                        Ids = info.Ammo,
                        Source = i => Weapons.IsUsableAmmoFor(i, info) && TaskSpawner.IsRestockSource(i, character) && !Armory.InsideWeapon(i) && !Armory.IsLocked(i, character),
                        WholeStack = true
                    });
                }
            }
            AddLightNeed(list, gun);
        }

        /// <summary>
        /// Out in the water a gun beats a club, but only a gun it can feed: ranged weapons that are loaded or have
        /// ammo in the bot's pockets or within its reach aboard first (more ammo to go, more points), then by combat
        /// value. An empty gun with nothing that fits and still shoots (spent magazines don't) ranks below any club.
        /// </summary>
        /// <summary>
        /// The weapon a better one replaced goes back to the armory (through the unload chore, before setting out) rather
        /// than coming along as a second gun: guns replace guns, clubs replace clubs; one a player handed over or the
        /// armory issued stays.
        /// </summary>
        private void RetireReplaced(KitNeed need)
        {
            var old = need.Replaces;
            if (old == null || old == need.Specific || old.Removed || old.GetRootInventoryOwner() != character) { return; }
            if (Armory.IsIssued(old) || Tidy.IsGiven(old, character) || Tidy.IsLoadout(character, old)) { return; }
            if (Weapons.Get(old)?.Ranged != Weapons.Get(need.Specific)?.Ranged) { return; }
            haul.Add(old);
            Escort.Log(character, $"換用 {need.Specific.Name}，{old.Name} 放回去（不帶兩把）");
        }

        /// <summary>The gun it will fight with has nothing in it but a magazine in the pockets: load it now, not out there.</summary>
        private void LoadGun()
        {
            foreach (var gun in character.Inventory.FindAllItems(Weapons.IsWeapon, recursive: true))
            {
                var info = Weapons.Get(gun);
                if (info == null || !info.Ranged || info.Ammo.Length == 0 || gun.OwnInventory == null || Armory.IsLoaded(gun, character, info)) { continue; }
                var ammo = character.Inventory.FindItem(i => Weapons.IsUsableAmmoFor(i, info) && !Armory.InsideWeapon(i) && gun.OwnInventory.CanBePut(i), recursive: true);
                if (ammo != null && gun.OwnInventory.TryPutItem(ammo, character)) { Escort.Log(character, $"{gun.Name} 裝上 {ammo.Name}"); }
            }
        }

        /// <summary>
        /// Kit that ended up in its hands (the slots were full when it picked it up) goes into a slot or a bag: drawing
        /// the gun later would otherwise drop it, out in the water for good.
        /// </summary>
        private void StashHands()
        {
            foreach (var item in character.HeldItems.ToList())
            {
                if (item == null || Weapons.IsWeapon(item) || DivingGear.IsDivingGear(item) || !IsKit(item)) { continue; }
                if (character.TryPutItemInAnySlot(item) || Pockets.TryPack(character, item)) { continue; }
                Escort.Log(character, $"{item.Name} 拿在手上（背包和袋子都滿了）", Color.Orange);
            }
        }

        /// <summary>
        /// The same ammo-aware value as the boarding armory (<see cref="Armory.WeaponValue"/>, with the rounds it takes
        /// along): out there nothing can be fetched, so a strong gun with one magazine loses to a weaker one it can feed.
        /// Any gun that still shoots beats a club in the water.
        /// </summary>
        private float WeaponScore(Item item, WeaponInfo info)
        {
            if (info == null || !info.IsWeapon) { return 0f; }
            if (Armory.WeaponValue(item, character, info, Math.Max(1f, info.Score), Escort.Settings.Ammo, canFetch: true) is not float value) { return 0.5f; }
            return value + (info.Ranged ? 1000f : 0f);
        }

        private string AmmoNote(Item weapon)
        {
            var info = Weapons.Get(weapon);
            if (info == null || info.Ammo.Length == 0) { return "不用彈藥"; }
            float rounds = Armory.Rounds(weapon, character, info, canFetch: true);
            return rounds <= 0f ? "沒有彈藥" : $"彈藥約 {rounds:0.#} 份";
        }

        /// <summary>Seconds of cutting a helper should have fuel for (a full bag of minerals).</summary>
        private const float EscortCutting = 60f;

        private void AddCutterNeeds(List<KitNeed> list)
        {
            // One nothing aboard fuels is no use: another one instead.
            var tool = Cutters.Carried(character, ready: false) is Item own && Cutters.Score(character, own) > 0f ? own : null;
            if (tool == null)
            {
                list.Add(new KitNeed
                {
                    Key = "cutter",
                    Label = "切割器",
                    Have = () => Cutters.Carried(character, ready: false) is Item c && Cutters.Score(character, c) > 0f ? 1f : 0f,
                    Has = Cutters.Is,
                    Ids = new[] { Cutters.Tag },
                    Source = i => Cutters.IsSource(character, i),
                    Score = i => Cutters.Score(character, i),
                    Borrow = i => Cutters.Score(character, i) > 0f
                });
                return;
            }
            list.Add(new KitNeed { Key = "cutterheld", Label = tool.Name, Have = () => 1f, Has = i => i == tool || i.Container == tool });
            if (!Cutters.Ready(tool) && character.CurrentHull != null)
            {
                if (Cutters.Reload(character, tool, keepOne: false) is string done) { Escort.Log(character, done); }
                else
                {
                    list.Add(new KitNeed
                    {
                        Key = "cutterfuel",
                        Label = $"{tool.Name} 的{Cutters.FuelName(tool)}",
                        // Fetched it's put in the next time round.
                        Have = () => Cutters.Ready(tool) || Cutters.CarriedFuel(character, tool).Any() ? 1f : 0f,
                        Has = i => Cutters.IsFuel(tool, i),
                        Ids = Cutters.FuelIds(tool).ToArray(),
                        Source = i => Cutters.IsFuelSource(character, tool, i, 20f)
                    });
                    return;
                }
            }
            // Batteries last for a handful of minerals (oxygen for dozens: the spare tank does for that).
            int spares = Cutters.Spares(tool, EscortCutting);
            if (spares > 0)
            {
                list.Add(new KitNeed
                {
                    Key = "cutterspare",
                    Label = $"{tool.Name} 備用的{Cutters.FuelName(tool)}",
                    Count = spares,
                    Have = () => Cutters.CarriedFuel(character, tool).Count(),
                    Has = i => Cutters.IsFuel(tool, i) && i.Container != tool,
                    Ids = Cutters.FuelIds(tool).ToArray(),
                    Source = i => Cutters.IsFuelSource(character, tool, i, 60f)
                });
            }
        }

        private AIObjective CreateKitObjective(KitNeed need)
        {
            if (need.Wear != null)
            {
                Outfit.Reserve(need.Wear, character, 90.0);
                return new AIObjectiveChangeClothes(character, objectiveManager, need.Wear, InvSlotType.Bag);
            }
            if (need.Specific != null)
            {
                return new AIObjectiveGetItem(character, need.Specific, objectiveManager, equip: false)
                {
                    MustBeSpecificItem = true,
                    AllowStealing = false,
                    SpeakIfFails = false
                };
            }
            if (need.Fill != null)
            {
                var swap = new AIObjectiveContainItem(character, Tags.OxygenSource, need.Fill, objectiveManager)
                {
                    ItemCount = 1,
                    ConditionLevel = need.FillCondition,
                    RemoveExistingWhenNecessary = true,
                    RemoveExistingPredicate = need.RemoveOld,
                    AllowToFindDivingGear = false,
                    AllowDangerousPressure = true
                };
                if (need.Fill.HasSubContainers) { swap.TargetSlot = need.Fill.FindSuitableSubContainerIndex(Tags.OxygenSource); }
                return swap;
            }
            return new AIObjectiveGetItem(character, need.Ids, objectiveManager, equip: false, checkInventory: false)
            {
                ItemCount = 1,
                AllowStealing = false,
                SpeakIfFails = false,
                AllowToFindDivingGear = false,
                TakeWholeStack = need.WholeStack,
                // Vanilla counts what it carries through the same filter: a source filter that excludes carried items
                // ("on a shelf") never counts the one it just took, and it picks up more until its pockets are full.
                ItemFilter = i => i.GetRootInventoryOwner() == character || need.Source(i),
                GetItemPriority = need.Score
            };
        }

        private void KitDone(KitNeed need, bool completed)
        {
            RemoveSubObjective(ref kitObjective);
            double now = Timing.TotalTime;
            float have = need.Have();
            kitCheckUntil = 0.0;
            JobDone();
            aboard.Remove(need.Key);
            if (have > kitStartMeasure)
            {
                kitBackoff.Remove(need.Key);
                if (!gotten.TryGetValue(need.Key, out var times)) { gotten[need.Key] = times = new List<double>(); }
                times.RemoveAll(t => now - t > RegetWindow);
                times.Add(now);
                if (times.Count > MaxRegets)
                {
                    // Got it again and again: something keeps taking it away (no room, tidying, a swap in the hands).
                    times.Clear();
                    kitBackoff[need.Key] = (now + RegetBackoff, 1);
                    Escort.Log(character, $"{need.Label} 一直拿到又不見（身上放不下或被收走）→ {RegetBackoff / 60:0} 分鐘內不再拿", Color.Orange);
                    return;
                }
                Escort.Log(character, $"拿到 {need.Label}（{have:0.#}/{need.Count:0.#}）");
                if (need.Specific != null) { RetireReplaced(need); }
                LoadGun();
                StashHands();
                return;
            }
            kitBackoff.TryGetValue(need.Key, out var backoff);
            int failures = backoff.Failures + 1;
            kitBackoff[need.Key] = (now + KitRetry * (1 << Math.Min(failures - 1, 3)), failures);
            Escort.Log(character, $"沒拿到 {need.Label}{(completed ? "" : "（路線不通或被拿走）")}，{KitRetry * (1 << Math.Min(failures - 1, 3)):0} 秒後再試", Color.Orange);
        }
    }
}
