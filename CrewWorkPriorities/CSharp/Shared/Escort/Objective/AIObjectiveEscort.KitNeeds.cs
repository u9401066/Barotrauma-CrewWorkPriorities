using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What belongs in the kit: air, weapon and ammunition, cutter, bag, medicine.</summary>
    internal sealed partial class AIObjectiveEscort
    {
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
            var bag = Outfit.FindBag(character, GameClock.Now, Role == EscortRole.Assist ? Outfit.Ore : null);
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
                    Source = i => Scooters.Charged(i) && Loadout.IsRestockSource(i, character),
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
                    Have = () => Loadout.CountCarried(character, e),
                    Has = e.Matches,
                    Ids = e.SearchIds,
                    Source = i => Loadout.IsRestockSource(i, character),
                    Score = i => Loadout.ScoreItem(e, i)
                });
            }
            AddBagNeed(list);
            return list;
        }

        private bool IsSpareTank(Item i) =>
            i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= SpareTankMin && (i.Container == null || i.Container.HasTag("mobilecontainer".ToIdentifier()));

        /// <summary>
        /// B14 (2.26.0): the weapons other escorts are out to fetch. On 12-23 two guards went for one rifle, and the second found it gone and
        /// lost 10 s. One that left without it, or couldn't get at it and waits, holds it back from nobody.
        /// </summary>
        private HashSet<Item> SpokenFor()
        {
            var taken = new HashSet<Item>();
            double now = GameClock.Now;
            foreach (var c in Character.CharacterList)
            {
                if (c == character || !Config.IsManagedBot(c) || Escort.Of(c) is not AIObjectiveEscort other || other.Abandon || Escort.IsAway(c)) { continue; }
                foreach (var need in other.lastNeeds)
                {
                    if (need.Specific == null || need.Have() >= need.Count || (other.kitBackoff.TryGetValue(need.Key, out var wait) && now < wait.NextTry)) { continue; }
                    taken.Add(need.Specific);
                }
            }
            return taken;
        }

        /// <summary>
        /// Out in the water a gun beats a club, but only a gun it can feed: ranged weapons that are loaded or have
        /// ammo in the bot's pockets or within its reach aboard first (more ammo to go, more points), then by combat
        /// value. An empty gun with nothing that fits and still shoots (spent magazines don't) ranks below any club.
        /// </summary>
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
            var spoken = SpokenFor();
            foreach (var item in Armory.LooseWeapons(GameClock.Now))
            {
                // Promised to somebody else: the one this bot was just fetching when it was sent out is still its own.
                if (!Armory.IsLoose(item) || Armory.IsIssued(item) || spoken.Contains(item) || Armory.Promised(item, character) || Sidearm.Reserved(item, character)) { continue; }
                var info = Weapons.Get(item);
                // Empty with nothing to feed it within reach: not worth taking out.
                float score = Armory.DrawScore(character, item, held, WeaponScore(item, info), threshold - heldScore, Auto);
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
                if (Note($"pick{weapon.ID}", GameClock.Now, 600.0))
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
                        Source = i => Armory.MayFetch(i, info, character),
                        WholeStack = true
                    });
                }
            }
            AddLightNeed(list, gun);
        }

        /// <summary>
        /// The weapon a better one replaced goes back to the armory (through the unload chore, before setting out) rather
        /// than coming along as a second gun: guns replace guns, clubs replace clubs; one a player handed over or the
        /// armory issued stays.
        /// </summary>
        private void RetireReplaced(KitNeed need)
        {
            var old = need.Replaces;
            if (old == null || old == need.Specific || old.Removed || old.GetRootInventoryOwner() != character) { return; }
            // 2.26.2: one the armory handed out goes too when a heavy one takes its place (it went out with both).
            bool swapped = Weapons.Get(old)?.Tier == WeaponTier.Heavy && Weapons.Get(need.Specific)?.Tier == WeaponTier.Heavy;
            if ((Armory.IsIssued(old) && !swapped) || Tidy.IsGiven(old, character) || Tidy.IsLoadout(character, old)) { return; }
            if (Weapons.Get(old)?.Ranged != Weapons.Get(need.Specific)?.Ranged || Armory.KeepsBeside(character, old, need.Specific)) { return; }
            Armory.Unissue(old);
            haul.Add(old);
            strays.Add(old);
            foreach (var rounds in Armory.RoundsLeftOver(character, old))
            {
                haul.Add(rounds);
                strays.Add(rounds);
            }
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
    }
}
