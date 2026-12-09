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
            public double NextTry;
            /// <summary>Items the bot failed to get (unreachable or interrupted) -> time to try them again.</summary>
            public readonly Dictionary<Item, double> Ignored = new Dictionary<Item, double>();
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
                if (worn == null || !wear.Matches(worn)) { return null; }
                // Never take off diving gear or a bag/toolbelt with things in it for a better one.
                if (DivingGear.IsDivingGear(worn) || worn.OwnInventory != null) { return null; }
                baseline = ScoreItem(entry, worn);
            }
            else
            {
                int count = ((CarryEntry)entry).Count;
                var carried = character.Inventory.FindAllItems(entry.Matches, recursive: true);
                if (carried.Count < count) { return null; }
                baseline = carried.Select(i => ScoreItem(entry, i, character)).OrderByDescending(s => s).ElementAt(count - 1);
            }
            long started = Perf.Begin();
            var best = Scan(entry, fill: false)
                .Where(i => entry.Matches(i) && i.Condition > 0 && (wear == null || wear.FitsSlot(i)) && !(ignored.TryGetValue(i, out double until) && now < until))
                // A precious tool only when listed by its identifier (a tag match would bypass Precious.CheckItem).
                .Where(i => !Precious.IsPrecious(i) || entry.Items.Contains(i.Prefab.Identifier))
                .Where(i => i.GetRootInventoryOwner() != character && IsRestockSource(i, character))
                .Select(i => (item: i, score: ScoreItem(entry, i, character)))
                .Where(p => p.score > baseline + 0.01f)
                .OrderByDescending(p => p.score)
                .ThenBy(p => Vector2.DistanceSquared(p.item.WorldPosition, character.WorldPosition))
                .Select(p => p.item)
                .FirstOrDefault();
            Perf.End(PUpgrade, started);
            return best;
        }

        /// <summary>Puts the replaced (worst) item back where the new one came from; keeps it if that fails.</summary>
        private static void FinishUpgrade(Character character, GearEntry entry, UpgradeState us, double now)
        {
            if (entry is WearEntry wear)
            {
                FinishWearUpgrade(character, wear, us, now);
                return;
            }
            int count = ((CarryEntry)entry).Count;
            string message = $"[CWP] {character.Name} 換用較好的 {us.Target.Name}";
            Speech.Say(character, Talk.Chatter, Topic.Outfit, $"換用比較好的{us.Target.Name}。", "cwpupgrade", 120f);
            var carried = character.Inventory.FindAllItems(entry.Matches, recursive: true);
            if (carried.Count > count)
            {
                var old = carried.Where(i => i != us.Target).OrderBy(i => ScoreItem(entry, i, character)).First();
                if (us.Source?.Owner != null && !us.Source.Owner.Removed && us.Source.TryPutItem(old, character))
                {
                    message += $"，{old.Name} 放回原處";
                }
            }
            DebugConsole.NewMessage(message, Color.LightGreen);
        }

        /// <summary>Puts the fetched wearable on and the old one back where the new one came from.</summary>
        private static void FinishWearUpgrade(Character character, WearEntry wear, UpgradeState us, double now)
        {
            var old = WornItem(character, wear);
            if (old == us.Target) { return; }
            // Put on diving gear or a bag meanwhile: keep it, the better one goes back.
            if (old != null && (DivingGear.IsDivingGear(old) || old.OwnInventory != null))
            {
                us.Ignored[us.Target] = now + UpgradeIgnoreTime;
                bool back = us.Source?.Owner != null && !us.Source.Owner.Removed && us.Source.TryPutItem(us.Target, character);
                DebugConsole.NewMessage($"[CWP] {character.Name} 沒換 {us.Target.Name}（身上穿著 {old.Name}）{(back ? "，放回原處" : "")}", Color.Orange);
                return;
            }
            if (character.AIController is not HumanAIController ai ||
                !ai.TakeItem(us.Target, character.Inventory, equip: true, wear: true, dropOtherIfCannotMove: false, allowSwapping: true, storeUnequipped: false) ||
                WornItem(character, wear) != us.Target)
            {
                // Don't keep fetching the same one; put it back if possible.
                us.Ignored[us.Target] = now + UpgradeIgnoreTime;
                bool returned = us.Source?.Owner != null && !us.Source.Owner.Removed && us.Source.TryPutItem(us.Target, character);
                DebugConsole.NewMessage($"[CWP] {character.Name} 換不上 {us.Target.Name}（{DescribeWear(character, wear)}）{(returned ? "，放回原處" : "")}", Color.Orange);
                return;
            }
            string message = $"[CWP] {character.Name} 換穿較好的 {us.Target.Name}";
            Speech.Say(character, Talk.Chatter, Topic.Outfit, $"換上比較好的{us.Target.Name}。", "cwpupgrade", 120f);
            if (old != null && old.GetRootInventoryOwner() == character && us.Source?.Owner != null && !us.Source.Owner.Removed && us.Source.TryPutItem(old, character))
            {
                message += $"，{old.Name} 放回原處";
            }
            DebugConsole.NewMessage(message, Color.LightGreen);
        }

        /// <summary>Earlier entries in the list dominate; prefer="value" ranks by price and quality instead.</summary>
        internal static float ScoreItem(GearEntry entry, Item item, Character bot = null)
        {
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
            return MathF.Pow(4f, entry.Items.Length - 1 - index) + Toolkit.Extra(bot, item);
        }
    }
}
