using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Room for the kit: stray things go back to the cabinets first, but only those that can go somewhere. 2.20.5's
    /// livelock: a knife and a grenade no cabinet took were "on their way back" for the whole order, so the kit never had
    /// room, the spare tank was never fetched and the guard went out with 20 % air; both rode along on every trip and came
    /// home as "loot". Now what has no cabinet doesn't block, and for air it makes way at once.
    /// </summary>
    internal sealed partial class AIObjectiveEscort
    {
        /// <summary>What the bot carried when the order was given: never reported as brought home.</summary>
        private readonly HashSet<Item> carriedAtOrder = new HashSet<Item>();
        /// <summary>What it put into the unload list to make room (not loot).</summary>
        private readonly HashSet<Item> strays = new HashSet<Item>();
        /// <summary>A stray thing no cabinet takes, made way for air: the container in the room it goes into instead.</summary>
        private readonly Dictionary<Item, Item> stashIn = new Dictionary<Item, Item>();
        /// <summary>Taken to a container in the room for air and that failed too: next time onto the floor.</summary>
        private readonly HashSet<Item> stashFailed = new HashSet<Item>();
        /// <summary>The item the running put-away is for.</summary>
        private Item stowing;

        /// <summary>Picked up out there: the unload list without the strays and what it had before the order.</summary>
        private List<Item> Brought() => haul.Where(i => !i.Removed && !strays.Contains(i) && !carriedAtOrder.Contains(i)).ToList();

        /// <summary>A put-away of it failed a moment ago (no cabinet took it): it is not on its way anywhere.</summary>
        private bool OnCooldown(Item item, double now) => itemCooldown.TryGetValue(item, out double until) && now < until;

        /// <summary>The air the escort fetches for itself: the spare tank (the suit's tank needs no slot, it is swapped).</summary>
        private static bool AirNeed(KitNeed need) => need.Key == "sparetank";

        /// <summary>
        /// The kit doesn't fit: first what it is meant to carry goes into its bags, then the stray things in its slots
        /// (not loadout, not kit, not a weapon or diving gear, nothing a player handed over) go back to the cabinets
        /// before it sets out. Things no cabinet took a moment ago don't count as on their way; with only those left it
        /// gives up (said once), except for air (<see cref="MakeWayForAir"/>). False if nothing can be freed.
        /// </summary>
        private bool Rearrange(KitNeed need, double now)
        {
            if (rearrangeAfter.TryGetValue(need.Key, out double until) && now < until) { return false; }
            bool possible = MakeRoom(need, now);
            if (!possible) { rearrangeAfter[need.Key] = now + SpaceInterval; }
            return possible;
        }

        private bool MakeRoom(KitNeed need, double now)
        {
            // The unload chore only runs in peace: otherwise nothing is on its way anywhere.
            bool calm = WorldState.Holds(Cond.Peace) && !DamageControl.Active;
            // Stray things already on their way back to the cabinets: the room comes once they're put away.
            if (calm && WaitingForRoom(now).Any()) { return true; }
            if (Pockets.PackNow(character) > 0 && RoomFor(need)) { return true; }
            if (character.Inventory is not CharacterInventory inv) { return false; }
            var clutter = Clutter(inv, includeHaul: !calm);
            // One trip, then check the actual slot again before sending anything else away.
            var stowable = calm ? clutter.Where(i => !OnCooldown(i, now)).Take(1).ToList() : new List<Item>();
            if (stowable.Count > 0)
            {
                foreach (var item in stowable)
                {
                    haul.Add(item);
                    strays.Add(item);
                }
                Escort.Log(character, $"身上放不下 {need.Label}：先把 {string.Join("、", stowable.Select(i => i.Name).Distinct())} 收回櫃子");
                return true;
            }
            if (calm && PutAwayForKit(need, inv, now)) { return true; }
            if (clutter.Count == 0) { return false; }
            bool air = AirNeed(need) && Escort.Settings.AirFirst;
            bool ammo = !air && AmmoFirst(need);
            if (Note($"stuck{need.Key}", now, 600.0))
            {
                Escort.Log(character, $"身上放不下 {need.Label}，而且 {string.Join("、", clutter.Select(i => i.Name).Distinct())} 收不掉（{(calm ? "剛試過，沒有櫃子收得下" : "現在不是平時，不收東西")}）→ " +
                    (air ? "氧氣優先：先騰出一格" : ammo ? "戰鬥中、槍沒有備彈：先放下最不值錢的一件" : "不等了，這次先不帶"), Color.Orange);
            }
            if (ammo) { return DropForAmmo(need, clutter); }
            return air && MakeWayForAir(need, clutter);
        }

        /// <summary>Escorts whose gun got its rounds by dropping clutter this round (8C-7; the 戰鬥協助 round line reads it).</summary>
        internal static int AmmoDrops { get => Mine.AmmoDrops; private set => Mine.AmmoDrops = value; }

        /// <summary>2.22.10 live check (escortammo): drops after which the gun's rounds (loaded and spare) did not grow (this round).</summary>
        internal static int AmmoDropsUnfed { get => Mine.AmmoDropsUnfed; private set => Mine.AmmoDropsUnfed = value; }

        /// <summary>How long after a drop the live check looks at the gun's rounds again when no fetch for it is running (s).</summary>
        private const double AmmoDropCheck = 30.0;
        /// <summary>When this escort last dropped clutter for rounds (NaN: none pending).</summary>
        private double ammoDropAt = double.NaN;
        /// <summary>The ammo need that drop was for.</summary>
        private KitNeed ammoDropNeed;
        /// <summary>The rounds it carried for that need at the drop, loaded ones included (<see cref="AmmoCarried"/>).</summary>
        private float ammoDropRounds;

        /// <summary>
        /// The rounds it carries for an ammo need, in the gun and in its pockets (carried-stack units). Recheck 5 (r5b-1):
        /// the spare count alone (the need's Have) fell back below one when the fetched stack went into the empty gun.
        /// Called once per drop and once per check, not per tick.
        /// </summary>
        private float AmmoCarried(KitNeed need)
        {
            float units = 0f;
            if (character.Inventory == null || need.Has == null) { return units; }
            foreach (var item in character.Inventory.FindAllItems(i => need.Has(i), recursive: true)) { units += Weapons.AmmoUnits(item); }
            return units;
        }

        /// <summary>
        /// 2.22.10 live check (escortammo): the drop fed nothing: once the fetch for its need has ended (<see
        /// cref="AmmoFetchEnded"/>), or <see cref="AmmoDropCheck"/> s after the drop while no fetch for it runs, the rounds it
        /// carries for that need (loaded and spare) did not grow and it still has less than one spare stack: counted once with
        /// one line. Recheck 5 (r5b-1): measured with the loaded rounds and at the end of the fetch, so a stack that went
        /// into the empty gun, or a walk to the cabinet longer than 30 s, no longer reads as unfed.
        /// </summary>
        private void CheckAmmoDrop(double now)
        {
            if (double.IsNaN(ammoDropAt) || now - ammoDropAt < AmmoDropCheck) { return; }
            // The fetch for it is still on its way: judged when it ends (AmmoFetchEnded).
            if (job == Job.Kit && kitNeed != null && ammoDropNeed != null && kitNeed.Key == ammoDropNeed.Key) { return; }
            JudgeAmmoDrop();
        }

        /// <summary>The kit fetch for <paramref name="need"/> ended (got or not): a pending drop for it is judged now.</summary>
        private void AmmoFetchEnded(KitNeed need)
        {
            if (double.IsNaN(ammoDropAt) || ammoDropNeed == null || need == null || need.Key != ammoDropNeed.Key) { return; }
            JudgeAmmoDrop();
        }

        /// <summary>Judges the pending drop once (see <see cref="CheckAmmoDrop"/>) and clears it.</summary>
        private void JudgeAmmoDrop()
        {
            ammoDropAt = double.NaN;
            var need = ammoDropNeed;
            ammoDropNeed = null;
            if (need == null || character.IsDead || need.Have() >= 1f || AmmoCarried(need) > ammoDropRounds + 0.001f) { return; }
            AmmoDropsUnfed++;
            Escort.Log(character, $"（自檢）為了 {need.Label} 放下雜物，槍裡和身上的子彈都沒有變多（escortammo）", Color.Orange);
        }

        /// <summary>
        /// 2.22.8 K5 (FIXPLAN-1218 8C-7, &lt;CombatFixes escortammo&gt;): in combat, aboard its own sub, the escort's gun has no
        /// spare rounds left and no slot is free for a stack: making way for it is worth a piece of clutter (12-18: 「身上沒空位放
        /// … 的彈藥 → 先不帶」 with a knife and a wrench in the pack, and the guard went on with an empty gun).
        /// </summary>
        private bool AmmoFirst(KitNeed need) =>
            Fixes.CombatEscortAmmo.On && need.Key.StartsWith("ammo", System.StringComparison.Ordinal) && need.Have() < 1f &&
            WorldState.Holds(Cond.Combat) && character.CurrentHull != null && HomeScope.IsHome(character.Submarine);

        /// <summary>
        /// 8C-7: the clutter piece worth least (ItemPrefab.DefaultPrice, Ref R121; none = 0) goes onto this room's floor, so the ammo stack
        /// fits. Loadout, kit, weapons, diving gear, air and what a player handed over are never clutter (<see cref="Clutter"/>).
        /// </summary>
        private bool DropForAmmo(KitNeed need, List<Item> clutter)
        {
            Item drop = null;
            int cheapest = int.MaxValue;
            foreach (var item in clutter)
            {
                int price = item.Prefab.DefaultPrice?.Price ?? 0;
                if (price < cheapest)
                {
                    drop = item;
                    cheapest = price;
                }
            }
            if (drop == null) { return false; }
            drop.Drop(character);
            if (drop.GetRootInventoryOwner() == character) { return false; }
            haul.Remove(drop);
            AmmoDrops++;
            ammoDropAt = GameClock.Now;
            ammoDropNeed = need;
            ammoDropRounds = AmmoCarried(need);
            Escort.Log(character, $"戰鬥中 {need.Label} 用完、身上沒空位 → 把最不值錢的 {drop.Name} 放在 {Storage.HullName(character.CurrentHull)} 的地上，騰位拿彈藥（escortammo）", Color.Orange);
            return RoomFor(need);
        }

        /// <summary>
        /// Stray things in its backpack slots that could go back to a cabinet (the fullest spare tank stays);
        /// <paramref name="includeHaul"/>: also those already on the unload list.
        /// </summary>
        private List<Item> Clutter(CharacterInventory inv, bool includeHaul)
        {
            var kept = Tidy.KeptFor(character);
            // One spare tank goes along (the fullest); more of them are just weight.
            var spare = inv.FindAllItems(IsSpareTank, recursive: true).OrderByDescending(i => i.ConditionPercentage).FirstOrDefault();
            var clutter = new List<Item>();
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] != InvSlotType.Any) { continue; }
                var item = inv.GetItemAt(i);
                if (item == null || (!includeHaul && haul.Contains(item)) || Tidy.IsGiven(item, character) || clutter.Contains(item)) { continue; }
                if (OutsideLoad.Protected(character, item)) { continue; }
                bool surplusTank = item.HasTag(Tags.OxygenSource) && item != spare;
                if (!surplusTank && (kept.Contains(item) || IsKit(item) || Weapons.IsWeapon(item) || DivingGear.IsDivingGear(item) || item.HasTag(Tags.OxygenSource)))
                {
                    continue;
                }
                clutter.Add(item);
            }
            return clutter;
        }

        /// <summary>
        /// The spare tank has no slot and the strays no cabinet: one of them goes into any container in this room that takes
        /// it (the unload chore takes it there), else onto this room's floor. A trip never starts without air because of a
        /// knife. Only aboard (home).
        /// </summary>
        private bool MakeWayForAir(KitNeed need, List<Item> clutter)
        {
            var room = character.CurrentHull;
            if (room == null || !HomeScope.IsHome(character.Submarine)) { return false; }
            // The unload chore only runs in peace: otherwise straight onto the floor.
            bool calm = WorldState.Holds(Cond.Peace) && !DamageControl.Active;
            foreach (var item in clutter)
            {
                if (!calm || stashFailed.Contains(item) || ContainerHere(item, room) is not Item into) { continue; }
                haul.Add(item);
                strays.Add(item);
                stashIn[item] = into;
                itemCooldown.Remove(item);
                Escort.Log(character, $"騰位給 {need.Label}：{item.Name} 沒有櫃子收 → 先放進這間的 {into.Name}（{Storage.HullName(room)}）");
                return true;
            }
            var drop = clutter[0];
            drop.Drop(character);
            if (drop.GetRootInventoryOwner() == character) { return false; }
            Escort.Log(character, $"騰位給 {need.Label}：{drop.Name} 沒有櫃子、這間也沒有容器收得下 → 先放在 {Storage.HullName(room)} 的地上", Color.Orange);
            return RoomFor(need);
        }

        /// <summary>
        /// The nearest cabinet, locker or shelf standing in the room that takes the item and may hold it (ownership). Real
        /// storage only (<see cref="MayStashIn"/>): 2.20.7 put a knife into the deconstructor's input (destroyed on the
        /// next press, and salvage and crate scrapping stopped on that machine for good) and could put a grenade into a
        /// wall-mounted detonator.
        /// </summary>
        private Item ContainerHere(Item item, Hull room)
        {
            Item best = null;
            float bestDistance = float.MaxValue;
            var origin = HomeScope.Origin(item, quiet: true);
            foreach (var c in Item.ContainerItems)
            {
                if (c.CurrentHull != room || !MayStashIn(c) || !c.IsInteractable(character)) { continue; }
                var container = c.GetComponent<ItemContainer>();
                if (container?.Inventory == null || !container.AllowAccess || !container.Inventory.CanBePut(item) || !container.ShouldBeContained(item, out _)) { continue; }
                if (!HomeScope.MayStore(origin, c) || c.OwnInventory?.Locked == true || !container.HasRequiredItems(character, addMessage: false)) { continue; }
                float d = Vector2.DistanceSquared(c.WorldPosition, character.WorldPosition);
                if (d < bestDistance)
                {
                    best = c;
                    bestDistance = d;
                }
            }
            return best;
        }

        /// <summary>
        /// A container a stray thing may be left in to make way for air: storage furniture at home (<see
        /// cref="Storage.IsHomeStorage"/>: no fabricator or deconstructor input, reactor, turret, engine, helm, nothing worn
        /// or carried), standing free (no crate on a shelf), and nothing one holds or mounts (a crate, a detonator) or
        /// operates. The smoke check reads it.
        /// </summary>
        internal static bool MayStashIn(Item c) =>
            c != null && !c.Removed && c.ParentInventory == null && Storage.IsHomeStorage(c) &&
            c.GetComponent<Holdable>() == null && c.GetComponent<Controller>() == null && !Weapons.IsWeapon(c);

        /// <summary>The put-away for an unload: into the container chosen for air, else vanilla's cleanup (a cabinet for it).</summary>
        private AIObjective StowObjective(Item item)
        {
            if (stashIn.TryGetValue(item, out var into) && !into.Removed && into.GetComponent<ItemContainer>() is ItemContainer container && container.Inventory.CanBePut(item))
            {
                return new AIObjectiveContainItem(character, item, container, objectiveManager) { AllowToFindDivingGear = false };
            }
            return new AIObjectiveCleanupItem(item, character, objectiveManager);
        }

        /// <summary>
        /// Vanilla is getting diving gear or a tank for the bot right now (find safety, a go-to's gear check): the suit's tank
        /// is left to it (said once a minute).
        /// </summary>
        private bool AirTaken(double now)
        {
            if (!DivingGear.GearTrip(character)) { return false; }
            if (Note("airtaken", now)) { Escort.Log(character, "原版正在幫自己找潛水裝或換氧氣瓶 → 潛水裝的氧氣瓶交給它，陪同先不另外去拿"); }
            return true;
        }

        /// <summary>Stray things the kit waits for (on their way to a cabinet, not just failed). The smoke check reads it.</summary>
        internal IEnumerable<Item> WaitingForRoom(double now) => haul.Where(i => !i.Removed && i.GetRootInventoryOwner() == character && !OnCooldown(i, now));
    }
}
