using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Something better: found aboard and swapped in, the old one left where the new one was.</summary>
    internal static partial class Loadout
    {
        private const double UpgradeScanInterval = 20.0;
        private const double UpgradeIgnoreTime = 300.0;

        internal sealed class UpgradeState
        {
            public AIObjective Objective;
            public Item Target;
            public Inventory Source;
            public Item Original;
            public double NextTry;
            /// <summary>Items the bot failed to get (unreachable or interrupted) -> time to try them again.</summary>
            public readonly Dictionary<Item, double> Ignored = new Dictionary<Item, double>();
        }

        /// <summary>
        /// Swapping for a better tool or wearable, ranked just below restocking or refilling the same entry: the trip, if something
        /// better lies aboard (or in our station) for an entry above <paramref name="above"/>. True if it started.
        /// </summary>
        private static bool TryUpgrade(AIObjectiveManager manager, Character character, Profile profile, TaskSpawner.BotState state, float above, double now)
        {
            GearEntry upgradeEntry = null;
            UpgradeState upgradeState = null;
            foreach (var entry in profile.Carry.Cast<GearEntry>().Concat(profile.Wear))
            {
                float priority = entry.Priority - 2f;
                if (!(entry.Upgrade || Toolkit.IsFor(entry)) || priority <= above || !WorldState.Holds(entry.When)) { continue; }
                if (!state.Upgrades.TryGetValue(entry, out var us))
                {
                    us = new UpgradeState();
                    state.Upgrades[entry] = us;
                }
                if (us.Objective != null || now < us.NextTry) { continue; }
                // Through every item aboard: repair tools (every bot that carries some) less often.
                us.NextTry = now + (entry.Upgrade ? UpgradeScanInterval : UpgradeScanInterval * 3.0);
                var candidate = FindUpgrade(character, entry, us.Ignored, now);
                if (candidate == null) { continue; }
                us.Target = candidate;
                upgradeEntry = entry;
                upgradeState = us;
                above = priority;
            }
            if (upgradeEntry == null) { return false; }
            var target = upgradeState.Target;
            upgradeState.Source = target.ParentInventory;
            upgradeState.Original = upgradeEntry is WearEntry oldSlot ? WornItem(character, oldSlot) : null;
            upgradeState.Objective = new AIObjectiveGetItem(character, target, manager, equip: false)
            {
                AllowStealing = false,
                SpeakIfFails = false,
                AllowToFindDivingGear = false,
                MustBeSpecificItem = true,
                AbortCondition = _ => target.GetRootInventoryOwner() != character &&
                    (target.Removed || target.ParentInventory != upgradeState.Source || !WorldState.Holds(upgradeEntry.When) ||
                    !MayFetch(target, character, exchange: true) || Outfit.Claimed(target, character) || BulkHaul.Claims(target) ||
                    Armory.IsLocked(target, character) || !ReadyUpgrade(upgradeEntry, target) || TakeGate.Judge(target) != PlayerFirstVerdict.Free ||
                    (upgradeEntry is WearEntry w && WornItem(character, w) != upgradeState.Original))
            };
            bool wearing = upgradeEntry is WearEntry, station = HomeScope.LyingPlace(target) == HomePlace.Station;
            Executor.Trips.Add(manager, upgradeState.Objective, new TripInfo(wearing ? GearKind.Wear : GearKind.Carry, $"{(wearing ? "換穿" : "換用")}{target.Name}", above,
                station && upgradeEntry.When == Cond.None ? Cond.Peace : upgradeEntry.When) { FromStation = station });
            return true;
        }

        /// <summary>
        /// Puts an item back where the better one was taken from (or that one itself); in our station it belongs there from then on
        /// (2.26.2). False: that place is gone or full.
        /// </summary>
        private static bool PutBack(UpgradeState us, Item item, Character character, GearEntry entry)
        {
            if (us.Source is not ItemInventory box || box.Locked || box.Container?.Item is not Item cabinet || cabinet.Removed ||
                item.Removed || item.GetRootInventoryOwner() != character ||
                AIObjectiveHandOver.Committed(character, item) ||
                !(item == us.Target ? Pockets.CanUseUpgrade(character, item, us.Objective, entry) : Pockets.CanOffer(character, item)) ||
                cabinet.GetRootInventoryOwner() is Character || !box.Container.HasRequiredItems(character, addMessage: false) ||
                !character.CanInteractWith(cabinet.GetRootInventoryOwner() as Item ?? cabinet, checkLinked: false) ||
                !box.TryPutItem(item, character) || item.ParentInventory != box) { return false; }
            if (HomeScope.LyingPlace(item) == HomePlace.Station) { HomeScope.StaysHere(item); }
            return true;
        }

        /// <summary>
        /// A strictly better-scoring item aboard than the worst one the bot needs to keep, or than the one it wears
        /// (a missing or different wearable is the normal fetch's job).
        /// </summary>
        private static Item FindUpgrade(Character character, GearEntry entry, Dictionary<Item, double> ignored, double now)
        {
            var wear = entry as WearEntry;
            float baseline;
            if (wear != null)
            {
                var worn = WornItem(character, wear);
                if (worn == null || !wear.Matches(worn) || Tidy.IsGiven(worn, character)) { return null; }
                // Never take off diving gear or a bag/toolbelt with things in it for a better one.
                if (DivingGear.IsDivingGear(worn) || worn.OwnInventory != null || CombatGear.Holds(character, wear.Slot) ||
                    Pockets.ReservedForDuty(character, worn) || Outfit.ChangedWithin(character, wear.Slot, now, Outfit.Settings.Hold)) { return null; }
                baseline = ScoreItem(entry, worn);
            }
            else
            {
                int count = ((CarryEntry)entry).Count;
                var carried = character.Inventory.FindAllItems(entry.Matches, recursive: true);
                var old = UpgradeSlot(carried, count, i => ScoreItem(entry, i, character), i => !AIObjectiveHandOver.Committed(character, i) && Pockets.CanOffer(character, i));
                if (old == null) { return null; }
                baseline = ScoreItem(entry, old, character);
            }
            long started = Perf.Begin();
            var best = Scan(entry, fill: false)
                .Where(i => entry.Matches(i) && i.Condition > 0 && (wear == null || wear.FitsSlot(i)) && !(ignored.TryGetValue(i, out double until) && now < until))
                // A precious tool only when listed by its identifier (a tag match would bypass Precious.CheckItem).
                .Where(i => Pockets.UpgradeAllowed(Precious.IsPrecious(i), entry.Items.Contains(i.Prefab.Identifier), Precious.HasHome(i)))
                .Where(i => ReadyUpgrade(entry, i) && TakeGate.Judge(i) == PlayerFirstVerdict.Free && !Fabrication.PlayerMade(i))
                .Where(i => i.GetRootInventoryOwner() != character && !BulkHaul.Claims(i) && MayFetch(i, character, exchange: true) && !Outfit.Claimed(i, character) && !Armory.IsLocked(i, character))
                .Select(i => (item: i, score: ScoreItem(entry, i, character)))
                .Where(p => p.score > baseline + 0.01f && !Pockets.ReservedForDuty(character, p.item, ownWear: wear != null))
                .OrderByDescending(p => p.score)
                .ThenBy(p => Vector2.DistanceSquared(p.item.WorldPosition, character.WorldPosition))
                .Select(p => p.item)
                .FirstOrDefault();
            Perf.End(PUpgrade, started);
            return best;
        }

        /// <summary>Only a genuine improvement to the required set counts. For ties, leave protected copies alone.</summary>
        internal static T UpgradeSlot<T>(IEnumerable<T> available, int need, Func<T, float> rate, Func<T, bool> free) where T : class
        {
            if (need <= 0) { return null; }
            var ranked = available.Select(item => (item, score: rate(item))).OrderByDescending(pair => pair.score).ToList();
            if (ranked.Count < need) { return null; }
            float cutoff = ranked[need - 1].score;
            return ranked.Where(pair => pair.score == cutoff).Select(pair => pair.item).FirstOrDefault(free);
        }

        /// <summary>Puts the replaced item back where the new one came from. Keeps it if that fails.</summary>
        private static void FinishUpgrade(Character character, GearEntry entry, UpgradeState us, double now)
        {
            if (entry is WearEntry wear)
            {
                FinishWearUpgrade(character, wear, us, now);
                return;
            }
            int count = ((CarryEntry)entry).Count;
            // A player, another job or a refill can change both items during the walk.
            var carried = character.Inventory.FindAllItems(entry.Matches, recursive: true);
            var old = UpgradeSlot(carried.Where(i => i != us.Target), count,
                i => ScoreItem(entry, i, character), i => !AIObjectiveHandOver.Committed(character, i) && Pockets.CanOffer(character, i));
            if (!carried.Contains(us.Target) || old == null || !WorldState.Holds(entry.When) ||
                AIObjectiveHandOver.Committed(character, us.Target) || !Pockets.CanUseUpgrade(character, us.Target, us.Objective, entry) ||
                !ReadyUpgrade(entry, us.Target) || ScoreItem(entry, us.Target, character) <= ScoreItem(entry, old, character) + 0.01f)
            {
                if (carried.Count > count && carried.Contains(us.Target)) { PutBack(us, us.Target, character, entry); }
                us.Ignored[us.Target] = now + UpgradeIgnoreTime;
                return;
            }
            string message = $"[CWP] {character.Name} 換用較好的 {us.Target.Name}";
            Speech.Say(character, Talk.Chatter, Topic.Outfit, $"換用比較好的{us.Target.Name}。", "cwpupgrade", 120f);
            if (PutBack(us, old, character, entry)) { message += $"，{old.Name} 放回原處"; }
            Log.Line(message, Color.LightGreen);
        }

        /// <summary>Puts the fetched wearable on and the old one back where the new one came from.</summary>
        private static void FinishWearUpgrade(Character character, WearEntry wear, UpgradeState us, double now)
        {
            var old = WornItem(character, wear);
            if (old == us.Target) { return; }
            if (old != us.Original || old == null || !WorldState.Holds(wear.When) || !ReadyUpgrade(wear, us.Target) ||
                !Pockets.Accessible(character, us.Target) || Pockets.ReservedForDuty(character, us.Target, ownWear: true) ||
                Pockets.ReservedForDuty(character, old) || CombatGear.Holds(character, wear.Slot) || Ownership.Dressed(character))
            {
                us.Ignored[us.Target] = now + UpgradeIgnoreTime;
                PutBack(us, us.Target, character, wear);
                return;
            }
            // Keep the old item if its suitability changed while fetching the upgrade.
            if (old != null && (DivingGear.IsDivingGear(old) || old.OwnInventory != null || Tidy.IsGiven(old, character) ||
                !wear.Matches(old) || ScoreItem(wear, old) >= ScoreItem(wear, us.Target)))
            {
                us.Ignored[us.Target] = now + UpgradeIgnoreTime;
                bool back = PutBack(us, us.Target, character, wear);
                Log.Line($"[CWP] {character.Name} 沒換 {us.Target.Name}（身上穿著 {old.Name}）{(back ? "，放回原處" : "")}", Color.Orange);
                return;
            }
            if (character.AIController is not HumanAIController ai ||
                !ai.TakeItem(us.Target, character.Inventory, equip: true, wear: true, dropOtherIfCannotMove: false, allowSwapping: true, storeUnequipped: false) ||
                WornItem(character, wear) != us.Target)
            {
                // Don't keep fetching the same one; put it back if possible.
                us.Ignored[us.Target] = now + UpgradeIgnoreTime;
                bool returned = PutBack(us, us.Target, character, wear);
                Log.Line($"[CWP] {character.Name} 換不上 {us.Target.Name}（{DescribeWear(character, wear)}）{(returned ? "，放回原處" : "")}", Color.Orange);
                return;
            }
            Outfit.MarkChanged(character, wear.Slot, now);
            string message = $"[CWP] {character.Name} 換穿較好的 {us.Target.Name}";
            Speech.Say(character, Talk.Chatter, Topic.Outfit, $"換上比較好的{us.Target.Name}。", "cwpupgrade", 120f);
            if (old != null && old.GetRootInventoryOwner() == character && PutBack(us, old, character, wear))
            {
                message += $"，{old.Name} 放回原處";
            }
            Log.Line(message, Color.LightGreen);
        }

        /// <summary>Earlier entries in the list dominate; prefer="value" ranks by price and quality instead.</summary>
        internal static float ScoreItem(GearEntry entry, Item item, Character bot = null)
        {
            if (entry.ReferenceWork != 0f) { return ToolScore(entry, item.Prefab, item.Quality); }
            if (entry.PreferValue)
            {
                float price = item.Prefab.DefaultPrice?.Price ?? 0;
                return 1f + price / 50f + item.Quality;
            }
            int index = Array.FindIndex(entry.Items, id => item.Prefab.Identifier == id || item.HasTag(id));
            // Affliction only (treats="burn"): the better the treatment, the higher (addictive ones a bit lower).
            if (entry.ByTreatment) { return entry.Matches(item) ? 1f + entry.TreatmentRank(item) / 10f : 0f; }
            // Equivalent treatments (treats="...") rank after everything listed.
            if (index < 0) { return entry.Matches(item) ? 0.5f : 0f; }
            return MathF.Pow(4f, entry.Items.Length - 1 - index) + Toolkit.Extra(bot, item.Prefab);
        }
    }
}
