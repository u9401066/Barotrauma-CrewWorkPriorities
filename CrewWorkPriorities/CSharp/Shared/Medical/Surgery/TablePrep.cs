using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.2: the operating tables are made ready in peace. Neurotrauma's operating table has three slots of its own: a
    /// gas tank (an analgesic tank numbs whoever lies on it), a filter (a dialyzer or a tox filter runs dialysis) and an
    /// organ crate; CWP never filled them, and the surgical kit stayed in a cabinet across the sub, fetched only after
    /// the patient was down (12-10: "the tools are aboard but nobody gets the table ready"). Now a caregiver, or an
    /// assistant, puts a charged tank and a filter into each table at home that lacks one, and keeps the instruments in
    /// a cabinet of the table's room: one surgical kit (its tools) and one of every other surgical item medical.xml
    /// locks for operations (<c>&lt;SurgeryRules lock&gt;</c>: drainage, needle, shears, antiseptic, implants, stents...), sutures ×4. One job at a time, at a chore's priority, only in peace; what can't be had is
    /// said once in ten minutes. &lt;Surgery prep="false"&gt;: as before.
    /// </summary>
    internal static class TablePrep
    {
        internal static Module Register() => new Module("手術台整備") { Tick = (m, c) => Update(), Reset = Reset };

        private const double Interval = 10.0;
        private const double JobLimit = 150.0;
        private const double ItemCooldown = 300.0;
        /// <summary>Hotfix 2.22.6.1 (H2, &lt;CareFixes prepsafe&gt;): a failed trip's item and shelf wait this long (seconds).</summary>
        private const double SafeCooldown = 600.0;
        private const double SayEvery = 600.0;
        private const float Priority = 20f;
        private static readonly Identifier TableTag = "operatingtable".ToIdentifier();
        /// <summary>What each slot of the table takes (in order): the gas, the filter.</summary>
        private static readonly Identifier[][] SlotTags =
        {
            new[] { "analgesictank".ToIdentifier() },
            new[] { "dialyzer".ToIdentifier(), "toxfilter".ToIdentifier() },
        };

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveManager Manager;
            public AIObjective Objective;
            public Item Item;
            public string What;
            public double Since;
        }

        private static Job job;
        private static double next;
        private static readonly Dictionary<Item, double> cooldown = new Dictionary<Item, double>();
        private static readonly Dictionary<string, double> said = new Dictionary<string, double>();

        public static void Reset()
        {
            job = null;
            next = 0.0;
            tableRooms.Clear();
            tableRoomsAt = double.NegativeInfinity;
            cooldown.Clear();
            said.Clear();
        }

        private static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority || !Surgery.Settings.Enabled || !Surgery.Settings.Prep || !(NtBridge.Present || Capabilities.Has(Capability.Surgery))) { return; }
            double now = Timing.TotalTime;
            Settle(now);
            if (job != null || now < next) { return; }
            next = now + Interval;
            if (!WorldState.Holds(Cond.Peace) || DamageControl.Active || WorldState.Boarded) { return; }
            foreach (var table in Item.ItemList.Where(i => !i.Removed && i.HasTag(TableTag) && AtHome(i.Submarine)).ToList())
            {
                if (TryStart(table, now)) { return; }
            }
        }

        private static bool AtHome(Submarine sub) => sub != null && HomeScope.PlaceOf(sub) != HomePlace.Away;

        /// <summary>The first thing this table lacks that can be had, given to a free hand. True when a job started.</summary>
        private static bool TryStart(Item table, double now)
        {
            var box = table.GetComponent<ItemContainer>();
            if (box?.Inventory == null) { return false; }
            foreach (var tags in SlotTags)
            {
                if (box.Inventory.AllItems.Any(i => tags.Any(i.HasTag) && i.Condition > 0f)) { continue; }
                var item = Find(table, i => tags.Any(i.HasTag) && i.Condition > 0f && box.CanBeContained(i));
                if (item == null) { Say(table, $"{table.Name}（{Storage.HullName(table.CurrentHull)}）缺 {string.Join("／", tags.Select(t => t.Value))}，船上沒有可用的", now); continue; }
                if (Start(table, item, box, $"放 {item.Name} 上 {table.Name}", now)) { return true; }
            }
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules == null || table.CurrentHull == null) { return false; }
            // The kit (its tools: scalpel, hemostat, retractors, drill, tweezers), then every other surgical item of
            // <SurgeryRules lock> that isn't one of the kit's tools: sutures, drainage, needle, shears, antiseptic, implants, stents...
            if (!rules.Kit.IsEmpty && InRoom(table, rules.Kit, 1, now)) { return true; }
            foreach (var id in rules.Lock.Where(id => !rules.KitTools.Contains(id) && id != rules.Kit).OrderBy(id => id == rules.Close ? 0 : 1).ThenBy(id => id.Value))
            {
                if (InRoom(table, id, id == rules.Close ? Sutures : 1, now)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// Kept by an operating table (storage leaves it there): in a room with a table at home, in a cabinet, and the
        /// table's gas or filter, the surgical kit or one of the surgical items of &lt;SurgeryRules lock&gt;.
        /// </summary>
        internal static bool Staged(Item item)
        {
            if (!Surgery.Settings.Prep || item?.CurrentHull == null || item.GetRootInventoryOwner() is Character) { return false; }
            var rules = MedicalKnowledge.SurgeryRules;
            var id = item.Prefab.Identifier;
            bool surgical = rules != null && (id == rules.Kit || rules.Lock.Contains(id)) || SlotTags.Any(tags => tags.Any(item.HasTag));
            return surgical && TableRooms().Contains(item.CurrentHull);
        }

        private static readonly HashSet<Hull> tableRooms = new HashSet<Hull>();
        private static double tableRoomsAt = double.NegativeInfinity;

        /// <summary>The rooms with an operating table at home, kept 10 seconds.</summary>
        private static HashSet<Hull> TableRooms()
        {
            double now = Timing.TotalTime;
            if (now - tableRoomsAt < Interval && now >= tableRoomsAt) { return tableRooms; }
            tableRoomsAt = now;
            tableRooms.Clear();
            foreach (var i in Item.ItemList)
            {
                if (!i.Removed && i.CurrentHull != null && i.HasTag(TableTag) && AtHome(i.Submarine)) { tableRooms.Add(i.CurrentHull); }
            }
            return tableRooms;
        }

        /// <summary>Sutures kept by a table (one closes a limb; an operation opens up to three).</summary>
        private const int Sutures = 4;

        /// <summary>
        /// At least <paramref name="want"/> of this item in the table's room, not carried; else the nearest one from
        /// elsewhere at home goes into a cabinet there. True when a job started. Nothing aboard: quiet (it's a list).
        /// </summary>
        private static bool InRoom(Item table, Identifier id, int want, double now)
        {
            var hull = table.CurrentHull;
            if (!ItemPrefab.Prefabs.ContainsKey(id)) { return false; }
            int have = Item.ItemList.Count(i => !i.Removed && i.Prefab.Identifier == id && i.CurrentHull == hull && i.Condition > 0f && i.GetRootInventoryOwner() is not Character);
            if (have >= want) { return false; }
            var item = Find(table, i => i.Prefab.Identifier == id && i.Condition > 0f && i.CurrentHull != hull);
            if (item == null) { return false; }
            if (Fixes.TablePrepSafe.On)
            {
                // Hotfix 2.22.6.1 (H2): the hand first, then a shelf that hand can really open (12-18: the decorative
                // NonInteractable medbay compartment was picked, "放不進" every 10-30 s for half an hour).
                var hand = Hand(item);
                if (hand == null) { return false; }
                var usable = ShelfFor(item, hull, hand, now);
                if (usable == null) { Say(table, $"{Storage.HullName(hull)} 沒有 bot 能用的櫃子放 {item.Name}", now); return false; }
                return Start(table, item, usable, $"把 {item.Name} 放到 {Storage.HullName(hull)} 的 {usable.Item.Name}（手術台旁 {have}/{want}）", now, hand);
            }
            var shelf = Item.ItemList.Where(i => !i.Removed && i.CurrentHull == hull && Storage.IsStorageLike(i) && i.GetRootInventoryOwner() is not Character && !i.HasTag(TableTag))
                .Select(i => i.GetComponent<ItemContainer>()).FirstOrDefault(c => c?.Inventory != null && c.Inventory.CanBePut(item));
            if (shelf == null) { Say(table, $"{Storage.HullName(hull)} 沒有放得下 {item.Name} 的櫃子", now); return false; }
            return Start(table, item, shelf, $"把 {item.Name} 放到 {Storage.HullName(hull)} 的 {shelf.Item.Name}（手術台旁 {have}/{want}）", now);
        }

        /// <summary>
        /// Hotfix 2.22.6.1 (H2, &lt;CareFixes prepsafe&gt;): a shelf in the table's room that <paramref name="bot"/> can put
        /// <paramref name="item"/> into (<see cref="ShelfRefuses"/>), not cooling down after a failed trip; null: none.
        /// </summary>
        internal static ItemContainer ShelfFor(Item item, Hull hull, Character bot, double now) =>
            ItemScan.World.Where(i => !i.Removed && i.CurrentHull == hull && Storage.IsStorageLike(i) && i.GetRootInventoryOwner() is not Character && !i.HasTag(TableTag) &&
                    !Cooling(i, now) && ShelfRefuses(i, bot, item) == null)
                .Select(i => i.GetComponent<ItemContainer>()).FirstOrDefault(c => c?.Inventory != null && c.Inventory.CanBePut(item));

        /// <summary>
        /// Hotfix 2.22.6.1 (H2): why <paramref name="bot"/> can't use <paramref name="shelf"/> for <paramref name="item"/> (null:
        /// it can): decoration nobody may open (NonInteractable), no access, locked, on fire, or the other home place's.
        /// </summary>
        internal static string ShelfRefuses(Item shelf, Character bot, Item item)
        {
            if (shelf == null) { return "沒有櫃子"; }
            if (shelf.NonInteractable || (bot != null && !shelf.IsInteractable(bot))) { return "不能互動（裝飾品）"; }
            if (bot != null && !shelf.HasAccess(bot)) { return "沒有權限"; }
            if (bot != null && Armory.IsLocked(shelf, bot)) { return "鎖著"; }
            if (shelf.CurrentHull == null || shelf.CurrentHull.FireSources.Count > 0) { return "起火或不在船艙裡"; }
            return item != null && !HomeScope.MayStore(item, shelf) ? "是另一處的櫃子" : null;
        }

        /// <summary>
        /// Hotfix 2.22.6.1 (H2, &lt;CareFixes prepsafe&gt;): why a table of <paramref name="place"/> doesn't take
        /// <paramref name="item"/> (null: it may): it belongs to the other home place or lies there (12-18: the ship's only
        /// surgical kit went to the station's floor), a player put it where it is, or the players' first claim holds it.
        /// </summary>
        internal static string ItemRefuses(Item item, HomePlace place)
        {
            var origin = HomeScope.Origin(item, quiet: true);
            if (origin != HomePlace.Away && origin != place) { return $"是{HomeScope.PlaceName(origin)}的"; }
            if (HomeScope.PlaceOf((item.RootContainer ?? item).Submarine) != place) { return "在另一處"; }
            if (Storage.PlayerPlaced(item)) { return "玩家放的"; }
            return TakeGate.Judge(item) != PlayerFirstVerdict.Free ? "玩家的（先讓玩家）" : null;
        }

        /// <summary>A failed trip's item or shelf is still cooling down.</summary>
        private static bool Cooling(Item i, double now) => cooldown.TryGetValue(i, out double until) && now < until;

        /// <summary>
        /// The nearest such item at home, not carried, not in another table, not cooling down after a failed try; hotfix
        /// 2.22.6.1 (H2, &lt;CareFixes prepsafe&gt;) only one the table's place may take (<see cref="ItemRefuses"/>).
        /// </summary>
        internal static Item Find(Item table, Func<Item, bool> wanted)
        {
            double now = Timing.TotalTime;
            bool safe = Fixes.TablePrepSafe.On;
            var place = HomeScope.PlaceOf(table.Submarine);
            return Item.ItemList
                .Where(i => !i.Removed && wanted(i) && AtHome(i.Submarine) && i.GetRootInventoryOwner() is not Character && !i.HiddenInGame &&
                    !(i.Container?.HasTag(TableTag) ?? false) && !Cooling(i, now) && !Hazards.Unsafe(i) && (!safe || ItemRefuses(i, place) == null))
                .OrderBy(i => Vector2.DistanceSquared(i.WorldPosition, table.WorldPosition))
                .FirstOrDefault();
        }

        /// <summary>A caregiver or an assistant who is free for a chore, the nearest to the item.</summary>
        private static Character Hand(Item item)
        {
            return Character.CharacterList
                .Where(c => Config.IsManagedBot(c) && WorldState.IsAvailable(c) && !c.IsIncapacitated && HomeScope.IsAtHome(c) &&
                    (WorldState.IsCaregiver(c) || c.Info?.Job?.Prefab?.Identifier == "assistant") && Idle(c))
                .OrderBy(c => Vector2.DistanceSquared(c.WorldPosition, item.WorldPosition))
                .FirstOrDefault();
        }

        private static bool Idle(Character c)
        {
            var current = (c.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective;
            return current == null || current is AIObjectiveIdle || current.Priority < Priority;
        }

        private static bool Start(Item table, Item item, ItemContainer to, string what, double now, Character hand = null)
        {
            var bot = hand ?? Hand(item);
            if (bot?.AIController is not HumanAIController ai) { return false; }
            var manager = ai.ObjectiveManager;
            // Hotfix 2.22.6.1 (H2, prepsafe): a failed trip keeps the item in the pocket (tidying puts it away), not on the floor.
            var objective = new AIObjectiveStockMove(bot, manager, item, to) { KeepOnFail = Fixes.TablePrepSafe.On };
            // 2.22.7 S7-11: shown as 手術台整備(…), not 整理彈藥(…); still Stock (damage control defers it).
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Stock, what.Length > 24 ? what.Substring(0, 24) : what, Priority, Cond.Peace) { Word = TripInfo.TablePrepWord });
            if (!manager.Objectives.Contains(objective)) { return false; }
            job = new Job { Bot = bot, Manager = manager, Objective = objective, Item = item, What = what, Since = now };
            Log.Detail(LogArea.Medical, $"[CWP 手術台] {bot.Name}：{what}（{item.Name} 從 {Where(item)}）", Color.LightBlue);
            return true;
        }

        private static string Where(Item item) => item.Container != null ? $"{item.Container.Name} @ {Storage.HullName(item.Container.CurrentHull)}" : $"地上 @ {Storage.HullName(item.CurrentHull)}";

        private static void Settle(double now)
        {
            if (job == null) { return; }
            var o = job.Objective;
            bool alive = !job.Bot.Removed && !job.Bot.IsDead;
            bool present = job.Manager.Objectives.Contains(o);
            if (alive && present && !o.IsCompleted && !o.Abandon && now - job.Since < JobLimit) { return; }
            if (present && !o.IsCompleted) { Executor.Trips.Drop(job.Manager, o, TripEnd.TimedOut, "手術台整備做太久"); }
            if (o.IsCompleted)
            {
                Log.Detail(LogArea.Medical, $"[CWP 手術台] {job.Bot.Name}：完成（{job.What}）", Color.LightGreen);
            }
            else
            {
                string why = (o as AIObjectiveStockMove)?.Failure ?? (!alive ? "人不在了" : !present ? "被更急的事打斷" : "太久沒完成");
                if (Fixes.TablePrepSafe.On && (o as AIObjectiveStockMove)?.Failure != null)
                {
                    // Hotfix 2.22.6.1 (H2): the item waits (Find reads it), and so does the shelf it failed on (ShelfFor reads it):
                    // before, only the shelf waited, and the shelf pick never asked, so the same trip ran every 10 s.
                    cooldown[job.Item] = now + SafeCooldown;
                    if ((o as AIObjectiveStockMove)?.FailedOn is Item on && on != job.Item) { cooldown[on] = now + SafeCooldown; }
                }
                else if ((o as AIObjectiveStockMove)?.FailedOn is Item failed) { cooldown[failed] = now + ItemCooldown; }
                else if ((o as AIObjectiveStockMove)?.Failure != null) { cooldown[job.Item] = now + ItemCooldown; }
                Log.Problem(LogArea.Medical, $"[CWP 手術台] {job.Bot.Name}：沒完成（{job.What}）：{why}", Color.Orange);
            }
            if (cooldown.Count > 64) { foreach (var k in cooldown.Where(p => p.Value < now).Select(p => p.Key).ToList()) { cooldown.Remove(k); } }
            job = null;
        }

        private static void Say(Item table, string text, double now)
        {
            string key = $"{table.ID}:{text}";
            if (said.TryGetValue(key, out double at) && now - at < SayEvery) { return; }
            if (said.Count > 64) { said.Clear(); }
            said[key] = now;
            Log.Problem(LogArea.Medical, $"[CWP 手術台] {text}", Color.Orange);
        }
    }
}
