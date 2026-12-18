using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 哨站補貨 (the station's restock, 2.20.7). The readiness list said "出港前從船上搬一些過去" and nobody did: the station
    /// ran out of ethanol with 27 full bottles aboard. Joined to our station and quiet, when its spares for a kind of its
    /// machines (Refuel.StationStock: its oxygen machines, its others) fall below &lt;Home reserveoxygen reservefuel&gt;, a
    /// free bot aboard carries the sub's spares over one at a time into a station cabinet, up to the reserve plus
    /// &lt;Upkeep restockextra&gt;, and only what the sub has above what it keeps (its readiness list, plus &lt;Upkeep
    /// medkeep&gt; of a fuel that is also a medical ingredient): <see cref="HomeScope.MayDraw"/> with
    /// <see cref="DrawNeed.Restock"/>. What is carried over becomes the station's (its origin record), so the carry-back
    /// leaves it there. A normal job at home: the station gate, no recall.
    /// </summary>
    internal static partial class Upkeep
    {
        private const double RestockEvery = 10.0;
        private const double TripLimit = 180.0;
        private const double RestockSkip = 600.0;

        /// <summary>One carry under way.</summary>
        private sealed class Trip
        {
            public Character Bot;
            public Item Item, Cabinet;
            public AIObjective Objective;
            public bool Oxygen;
            public double Started;
            /// <summary>2.21: its Errand lease expired (the bot hasn't been at it for the class's limit): given up like a timed-out carry.</summary>
            public bool Lapsed;
        }

        /// <summary>A kind being filled up: from how many, how many moved so far, what it is.</summary>
        private sealed class Series
        {
            public int From, Moved, Keep;
            public string Name;
        }

        private static Trip trip;
        private static double nextRestock;
        private static readonly Dictionary<Item, double> restockSkip = new Dictionary<Item, double>();
        private static readonly Dictionary<bool, Series> series = new Dictionary<bool, Series>();
        private static readonly HashSet<string> restockSaid = new HashSet<string>();
        private static readonly Dictionary<ItemPrefab, bool> ingredient = new Dictionary<ItemPrefab, bool>();
        private static int restocked;
        private static string restockNote, lastRestock;

        private static void ResetRestock()
        {
            trip = null;
            nextRestock = 0;
            restockSkip.Clear();
            series.Clear();
            restockSaid.Clear();
            ingredient.Clear();
            restocked = 0;
            restockNote = lastRestock = null;
        }

        /// <summary>
        /// Why a kind of the station's spares isn't restocked now (null: a carry may start), with what the sub keeps of it:
        /// enough there (or filled up), nothing of the sub's that counts there, or the sub has no surplus above what it keeps.
        /// </summary>
        internal static string RestockWhyNot(Refuel.StockLine line, bool filling, out int keep)
        {
            keep = 0;
            if (!RestockMore(filling, line.Have, line.Reserve, Settings.RestockExtra)) { return $"哨站有 {line.Have} 個（留 {line.Reserve}）夠了"; }
            var sample = line.SubSpares.FirstOrDefault();
            if (sample == null) { return "船上也沒有能用的"; }
            keep = SubKeep(Readiness.SubKeeps(sample), MedicalIngredient(sample.Prefab), Settings.MedKeep);
            return HomeScope.MayDraw(HomePlace.Sub, HomePlace.Station, DrawNeed.Restock, line.SubSpares.Count, keep, line.Have > 0)
                ? null : $"船上只有 {line.SubSpares.Count} 個、要留 {keep} 個";
        }

        /// <summary>A fuel that a medical recipe also takes (ethanol): the medic's share stays aboard. Read from the loaded recipes, any mod's.</summary>
        internal static bool MedicalIngredient(ItemPrefab prefab)
        {
            if (prefab == null) { return false; }
            if (ingredient.TryGetValue(prefab, out bool known)) { return known; }
            bool used = ItemPrefab.Prefabs.Any(p => MedicalCrafting.Medicine(p) && p.FabricationRecipes.Values.Any(r => r.RequiredItems.Any(ri => ri.ItemPrefabs.Contains(prefab))));
            ingredient[prefab] = used;
            return used;
        }

        /// <summary>Every few seconds while joined and quiet: follow the carry under way, or start the next one for a kind that is short.</summary>
        private static void StepRestock(double now)
        {
            if (trip != null)
            {
                FollowTrip(now);
                return;
            }
            if (now < nextRestock) { return; }
            nextRestock = now + RestockEvery;
            if (!Settings.Restock || HomeScope.Station == null || !HomeScope.Joined)
            {
                restockShort = 0;
                foreach (var kind in series.Keys.ToList()) { EndSeries(kind, 0); }
                restockSaid.Clear();
                restockNote = !Settings.Restock ? "關閉" : "沒有接上自家哨站";
                return;
            }
            string busy = Busy() ?? (HomeScope.Recall ? "要開船了" : null);
            if (busy != null)
            {
                restockNote = busy;
                return;
            }
            // 2.22.1 (<HomeFixes stationstock>): the station's spares are the home loop's Spares jobs now (Harbor), in loads.
            if (RestockYields)
            {
                foreach (var kind in series.Keys.ToList()) { EndSeries(kind, 0); }
                restockShort = 0;
                restockNote = "交給哨站備品工作（<HomeFixes stationstock>）";
                return;
            }
            restockNote = null;
            restockShort = 0;
            foreach (var line in Refuel.StationStock())
            {
                bool filling = series.ContainsKey(line.Oxygen);
                string why = RestockWhyNot(line, filling, out int keep);
                if (why == null) { restockShort++; }
                if (why != null)
                {
                    EndSeries(line.Oxygen, line.Have);
                    if (line.Have < line.Reserve && restockSaid.Add($"{line.Oxygen}{line.SubSpares.Count}"))
                    {
                        Log($"哨站的{line.Name}只剩 {line.Have} 個（要 {line.Reserve}），{why}，不搬", Color.Orange);
                    }
                    continue;
                }
                if (!filling) { series[line.Oxygen] = new Series { From = line.Have, Name = line.Name, Keep = keep }; }
                if (StartTrip(line, now)) { return; }
            }
        }

        /// <summary>The fullest spare of the sub's a free bot aboard can carry over, into a station cabinet that takes it.</summary>
        private static bool StartTrip(Refuel.StockLine line, double now)
        {
            foreach (var item in line.SubSpares)
            {
                if (item.Removed || (restockSkip.TryGetValue(item, out double until) && now < until)) { continue; }
                // The spare list is a few seconds old: one carried over meanwhile isn't the sub's any more.
                if (HomeScope.PlaceOf(item.Submarine) != HomePlace.Sub || HomeScope.Origin(item, quiet: true) != HomePlace.Sub || item.GetRootInventoryOwner() is Character) { continue; }
                var bot = PickCarrier(item);
                if (bot == null)
                {
                    restockNote = $"等有空的人搬{line.Name}";
                    return false;
                }
                // The station's cabinet for it, looked for as if it were the station's already (the ownership boundary would
                // refuse every station cabinet for a sub thing); it becomes the station's once the bot has it in hand.
                bool had = HomeScope.Recorded(item, out var before);
                HomeScope.Record(item, HomePlace.Station);
                var cabinet = StationCabinet(bot, item);
                Restore(item, had, before);
                var container = cabinet?.GetComponent<ItemContainer>();
                var manager = ((HumanAIController)bot.AIController).ObjectiveManager;
                if (container == null)
                {
                    restockSkip[item] = now + RestockSkip;
                    if (restockSaid.Add($"nocab{item.Prefab.Identifier}")) { Log($"哨站沒有櫃子放得下 {item.Name}，先不搬", Color.Orange); }
                    continue;
                }
                var move = new AIObjectiveMoveItem(bot, item, manager, null, container) { DropIfFails = false, Equip = false };
                Executor.Trips.Add(manager, move, new TripInfo(GearKind.Stock, $"補貨到哨站→{item.Name}", Settings.RestockPriority, Cond.None));
                if (!manager.Objectives.Contains(move)) { return false; }
                var t = new Trip { Bot = bot, Item = item, Cabinet = cabinet, Objective = move, Oxygen = line.Oxygen, Started = now };
                trip = t;
                RosterSweep.Claim(bot, ErrandSource.Restock, item.ID, $"補貨到哨站@{item.Name}", "Upkeep", WorkClass.Upkeep, cabinet.CurrentHull, move,
                    held: () => trip == t, lapse: () => t.Lapsed = true);
                Log($"{bot.Name} 從船上搬 {item.Name}（{item.ConditionPercentage:0}%）到哨站的 {cabinet.Name}（哨站 {line.Have}/{line.Reserve}，船上 {line.SubSpares.Count} 個、留 {series[line.Oxygen].Keep}）", Color.LightBlue);
                Speech.Say(bot, Talk.Chatter, Topic.Readiness, $"哨站的{item.Name}不夠了，我從船上搬過去。", "cwprestock", 300f, crew: true);
                return true;
            }
            return false;
        }

        /// <summary>
        /// The smoke check: the station cabinet a carry of this item would go to (as the restock looks for it: as if it were
        /// the station's already), null when none takes it; the record is left as it was.
        /// </summary>
        internal static Item ProbeCabinet(Character bot, Item item)
        {
            if (bot == null || item == null || HomeScope.Station == null) { return null; }
            bool had = HomeScope.Recorded(item, out var before);
            HomeScope.Record(item, HomePlace.Station);
            try { return StationCabinet(bot, item); }
            finally { Restore(item, had, before); }
        }

        /// <summary>
        /// The station cabinet for a carried-over spare (the item recorded as the station's already): zoned storage's choice
        /// for the station; else (the station has no zones, and outpost cabinets often carry no label the item knows) any
        /// plain container there that takes it, holds spares the machines draw from (<see cref="Storage.HoldsSpares"/>) and
        /// the ownership boundary allows, nearest to the station's machines.
        /// </summary>
        private static Item StationCabinet(Character bot, Item item)
        {
            var station = HomeScope.Station;
            if (Storage.ContainerIn(bot, item, HomePlace.Station) is Item chosen) { return chosen; }
            var machines = Refuel.StationLevels().Select(m => m.Machine.WorldPosition).ToList();
            Item best = null;
            float bestDistance = float.MaxValue;
            foreach (var i in Item.ContainerItems)
            {
                if (i.Removed || i.Submarine != station || i.CurrentHull == null || i.GetRootInventoryOwner() is Character || !HomeScope.MayStore(HomePlace.Station, i)) { continue; }
                if (!Storage.HoldsSpares(i) || i.HasTag("refuelableitem".ToIdentifier()) || !i.IsInteractable(bot) || Armory.IsLocked(item, bot)) { continue; }
                if (i.GetComponent<ItemContainer>() is not ItemContainer container || container.Inventory == null || !container.HasAccess(bot) || !container.Inventory.CanBePut(item)) { continue; }
                float d = machines.Count == 0 ? Vector2.Distance(i.WorldPosition, bot.WorldPosition) : machines.Min(p => Vector2.Distance(i.WorldPosition, p));
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>The item's origin record as it was before the carry.</summary>
        private static void Restore(Item item, bool had, HomePlace before)
        {
            if (had) { HomeScope.Record(item, before); } else { HomeScope.Forget(item); }
        }

        /// <summary>A free managed bot aboard the sub (it fetches on the sub's side) that the station gate lets go; the nearest to the item.</summary>
        private static Character PickCarrier(Item item)
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            var mainSub = Submarine.MainSub;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.IsDead || c.Removed || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                var current = manager.CurrentObjective;
                // 2.21: the common part through the roster. The carry goes into our station: far work for a tethered bot.
                bool legacy = WorldState.IsAvailable(c) && !WorldState.IsCaregiver(c) && !Escort.HasActiveOrders(manager) && Executor.Trips.Active(manager, out _) == null &&
                    !(current != null && current is not AIObjectiveIdle && current.Priority >= Settings.RestockPriority);
                var need = FreeNeed.Legacy(Settings.RestockPriority, FreeClaims.Caregiver | FreeClaims.Trip, FreeFlags.Far | FreeFlags.MainSub);
                if (!RosterSweep.Free(c, need, "Upkeep.PickCarrier", legacy)) { continue; }
                if (!WorldState.IsAboard(c, mainSub) || c.LockHands) { continue; }
                if (manager.CurrentOrder != null || manager.ForcedOrder != null || overhauls.ContainsKey(c) || RoundHolds(c)) { continue; }
                if (!item.IsInteractable(c) || Armory.IsLocked(item, c) || (item.Container != null && !item.Container.HasAccess(c))) { continue; }
                if (HomeScope.WhyNotAt(c, HomeScope.Station, HomeWork.Upkeep, false, quiet: true) != null) { continue; }
                float d = Vector2.Distance(c.WorldPosition, item.WorldPosition);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>The carry under way: done once the item lies in the station, else given up after a while or when the bot is taken off it.</summary>
        private static void FollowTrip(double now)
        {
            var t = trip;
            var item = t.Item;
            var manager = (t.Bot?.AIController as HumanAIController)?.ObjectiveManager;
            // In the bot's hands it is the station's now: put into the station's cabinet it stays there (no carry-back).
            if (!item.Removed && item.GetRootInventoryOwner() == t.Bot && (!HomeScope.Recorded(item, out var origin) || origin != HomePlace.Station))
            {
                HomeScope.Record(item, HomePlace.Station);
            }
            bool arrived = !item.Removed && item.GetRootInventoryOwner() is not Character && HomeScope.PlaceOf(item.Submarine) == HomePlace.Station;
            if (arrived)
            {
                trip = null;
                restocked++;
                if (series.TryGetValue(t.Oxygen, out var s)) { s.Moved++; }
                lastRestock = $"{item.Name} → {item.Container?.Name ?? "地上"}";
                // The spare list is rebuilt every few seconds: the next carry waits for it.
                nextRestock = now + 6.0;
                return;
            }
            bool running = manager != null && manager.Objectives.Contains(t.Objective) && !t.Objective.Abandon && !t.Objective.IsCompleted &&
                !t.Bot.IsDead && WorldState.IsAble(t.Bot) && !HomeScope.Recall && Busy() == null;
            if (running && now - t.Started < TripLimit && !t.Lapsed) { return; }
            trip = null;
            if (manager != null && manager.Objectives.Contains(t.Objective)) { manager.Objectives.Remove(t.Objective); }
            restockSkip[item] = now + RestockSkip;
            if (item.Removed) { return; }
            // Not arrived: it is the sub's again (on the bot it goes back by the usual put-away or the carry-back).
            HomeScope.Record(item, HomePlace.Sub);
            if (item.GetRootInventoryOwner() == t.Bot && t.Bot.AIController is HumanAIController ai && HomeScope.PlaceOf(t.Bot.Submarine) == HomePlace.Sub) { ai.StoreItem(item); }
            Log($"{t.Bot?.Name} 搬 {item.Name} 到哨站沒完成（{(running ? (t.Lapsed && now - t.Started < TripLimit ? "一直在做別的，租約逾時" : $"超過 {TripLimit:0} 秒") : "被打斷或做不到")}）→ {RestockSkip / 60:0} 分鐘內不再搬這個", Color.LightGray);
        }

        /// <summary>A kind's filling-up is over: one line with how many were carried over (the readiness list's shortage gone).</summary>
        private static void EndSeries(bool oxygen, int have)
        {
            if (!series.TryGetValue(oxygen, out var s)) { return; }
            series.Remove(oxygen);
            if (s.Moved == 0) { return; }
            Log($"搬 {s.Moved} {(oxygen ? "個" : "瓶")}{s.Name}到哨站（哨站備品 {s.From} → {(have > 0 ? have : s.From + s.Moved)}，船上留 {s.Keep}）", Color.LightGreen);
        }

        /// <summary>cwp_status: the restock.</summary>
        private static string RestockSummary()
        {
            if (!Settings.Restock) { return "哨站補貨：關閉"; }
            string state = trip != null ? $"{trip.Bot?.Name} 正在搬 {trip.Item.Name} 到哨站" : restockNote ?? "沒有要補的";
            return $"哨站補貨：搬了 {restocked} 個｜{state}{(lastRestock != null ? $"｜上一個 {lastRestock}" : "")}";
        }
    }
}
