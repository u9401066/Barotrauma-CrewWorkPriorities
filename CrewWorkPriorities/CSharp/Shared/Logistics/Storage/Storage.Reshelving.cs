using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Misplaced things moved back; what players put somewhere stays there.</summary>
    internal static partial class Storage
    {
        /// <summary>Postfix of ItemInventory.TryPutItem (both overloads): a player put it there on purpose.</summary>
        public static void PlayerPutPostfix(ItemInventory __instance, Item item, Character user, bool __result)
        {
            try
            {
                if (!__result || item == null || user == null || !user.IsPlayer || !Config.IsAuthority) { return; }
                var container = __instance?.Container?.Item;
                if (container == null || !IsStorage(container.RootContainer ?? container)) { return; }
                if (placedByPlayer.Count > 2048) { placedByPlayer.Clear(); }
                placedByPlayer[item] = Timing.TotalTime;
                if (!item.HasTag(PlacedTag)) { item.AddTag(PlacedTag); }
            }
            catch (Exception e) { ModLog.Error("Storage.PlayerPut", e); }
        }

        // ---------------- moving misplaced items ----------------

        /// <summary>
        /// Called from the bot's restock pass after tidying found nothing: one misplaced item to its zone, at the reshelve
        /// priority (below every task in <paramref name="above"/>), only in peace and only one move at a time crew-wide.
        /// </summary>
        internal static bool TryReshelve(AIObjectiveManager manager, Character character, float above, double now)
        {
            if (!Settings.Enabled || !Settings.Reshelve || !Config.Enabled || Settings.ReshelvePriority <= above) { return false; }
            if (move != null || now < nextScan) { return false; }
            if (!WorldState.Holds(Cond.Peace) || DamageControl.Active || WorldState.Boarded) { return false; }
            if (!WorldState.IsAvailable(character) || character.CurrentHull == null || !WorldState.IsCrewSub(character.Submarine)) { return false; }
            if (character.Inventory is not CharacterInventory inv || !HasFreeSlot(inv) || DivingGear.OrderKeepsGear(manager)) { return false; }
            var current = manager.CurrentObjective;
            if (current != null && current is not AIObjectiveIdle && current.Priority >= Settings.ReshelvePriority) { return false; }
            nextScan = now + ScanInterval;
            EnsureMap(now);
            var job = FindMisplaced(character, now);
            if (job == null) { return false; }
            var objective = new AIObjectiveMoveItem(character, job.Item, manager, null, job.To.Container)
            {
                TakeWholeStack = true,
                // Can't put it in: the bot keeps it and tidies it away later (never left on the floor).
                DropIfFails = false,
                Equip = false
            };
            job.Objective = objective;
            job.Bot = character;
            job.Started = now;
            move = job;
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Stow, $"歸位{job.Item.Name}", Settings.ReshelvePriority, Cond.Peace));
            if (job.Rotate)
            {
                DebugConsole.NewMessage($"[CWP 收納] 騰位：{character.Name} 把充好的 {job.Item.Name} 從 {job.From.Item.Name} 拿到 {job.To.Item.Name} @ {HullName(job.To.Item.CurrentHull)}，空出位置給沒電/沒氣的", Color.LightBlue);
                return true;
            }
            if (job.Refill)
            {
                DebugConsole.NewMessage($"[CWP 收納] {job.To.Why}：{character.Name} 把 {job.Item.Name}（剩 {job.Item.ConditionPercentage:0}%）從 {job.From.Item.Name} @ {HullName(job.From.Item.CurrentHull)} " +
                    $"拿到 {job.To.Item.Name} @ {HullName(job.To.Item.CurrentHull)}", Color.LightBlue);
                Speech.Say(character, Talk.Chatter, Topic.Tidy, $"{job.Item.Name}快沒了，拿去{job.To.Why}。", "cwprefill", 300f);
                return true;
            }
            DebugConsole.NewMessage($"[CWP 收納] 歸位：{character.Name} 把 {job.Item.Name}（屬於{Name(job.Want)}）從 {job.From.Item.Name} @ {HullName(job.From.Item.CurrentHull)}（{Name(job.From.Zone)}）" +
                $"搬到 {job.To.Item.Name} @ {HullName(job.To.Item.CurrentHull)}（{Name(job.To.Zone)}，{job.To.Why}）", Color.LightBlue);
            Speech.Say(character, Talk.Chatter, Topic.Tidy, $"{job.Item.Name}放錯地方了，我拿回{Name(job.Want)}。", "cwpreshelve", 300f);
            return true;
        }

        private static bool HasFreeSlot(CharacterInventory inv)
        {
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null) { return true; }
            }
            return false;
        }

        /// <summary>
        /// Tank shelves, oxygen generators and charging docks at home (any mod using vanilla's tags): our sub's, and our
        /// station's while it is joined (a spent station tank tops up on the station's own shelf; who may use which is
        /// the ownership boundary's, <see cref="HomeScope.MayStore(HomePlace, Item)"/>).
        /// </summary>
        internal static IEnumerable<Item> Refillers(bool battery) =>
            Item.ContainerItems.Where(i => !i.Removed && IsRefiller(i, battery) && i.CurrentHull != null && HomeScope.IsHome(i.Submarine));

        /// <summary>
        /// The nearest shelf/dock of the right kind with room for <paramref name="item"/> that the bot may use, in the item's
        /// own home place (a spent station tank never goes onto the sub's shelf, nor the reverse).
        /// </summary>
        internal static Item NearestRefiller(Item item, bool battery, Character character, Vector2 from)
        {
            Item best = null;
            float bestDistance = float.MaxValue;
            var origin = HomeScope.Origin(item);
            foreach (var refiller in Refillers(battery))
            {
                var container = refiller.GetComponent<ItemContainer>();
                if (container == null || !refiller.HasAccess(character) || !refiller.IsInteractable(character) || !container.Inventory.CanBePut(item)) { continue; }
                if (!HomeScope.MayStore(origin, refiller)) { continue; }
                if (!container.ShouldBeContained(item, out _)) { continue; }
                float distance = Vector2.DistanceSquared(from, refiller.WorldPosition);
                if (distance >= bestDistance) { continue; }
                bestDistance = distance;
                best = refiller;
            }
            return best;
        }

        /// <summary>A spent tank or cell lying in a cabinet: to the nearest shelf or dock that tops it up.</summary>
        private static Move FindRefill(Character character, double now)
        {
            Move best = null;
            float bestDistance = float.MaxValue;
            foreach (var from in boxes.Values)
            {
                if (from.Item.Removed || from.Item.HasTag("securecontainer".ToIdentifier()) || !from.Item.HasAccess(character) || !from.Item.IsInteractable(character)) { continue; }
                foreach (var item in from.Container.Inventory.AllItems)
                {
                    if (!NeedsRefill(item, out bool battery) || item.ConditionPercentage >= RefillTripBelow || IsRefiller(from.Item, battery) || !Movable(item, character, now)) { continue; }
                    float distance = Vector2.Distance(character.WorldPosition, from.Item.WorldPosition);
                    if (distance >= bestDistance) { continue; }
                    var refiller = NearestRefiller(item, battery, character, from.Item.WorldPosition);
                    if (refiller == null)
                    {
                        // Every shelf/dock is full, of topped-up ones nobody took: one of those goes into this cabinet,
                        // and the spent one takes its place on the next round.
                        if (MakeRoom(item, battery, from, character, now) is Move rotate)
                        {
                            bestDistance = distance;
                            best = rotate;
                            break;
                        }
                        continue;
                    }
                    bestDistance = distance;
                    var want = ZoneOf(item.Prefab);
                    best = new Move
                    {
                        Item = item,
                        From = from,
                        To = new Box { Item = refiller, Container = refiller.GetComponent<ItemContainer>(), Zone = BoxOf(refiller)?.Zone ?? want, Why = battery ? "充電" : "充氣" },
                        Want = want,
                        Refill = true
                    };
                    break;
                }
            }
            return best;
        }

        /// <summary>A topped-up tank/cell on a full shelf/dock of the right kind, to the cabinet the spent one waits in.</summary>
        private static Move MakeRoom(Item spent, bool battery, Box cabinet, Character character, double now)
        {
            foreach (var refiller in Refillers(battery))
            {
                var container = refiller.GetComponent<ItemContainer>();
                if (container?.Inventory == null || !refiller.HasAccess(character) || !refiller.IsInteractable(character)) { continue; }
                if (!container.ShouldBeContained(spent, out _)) { continue; }
                var full = container.Inventory.AllItems.FirstOrDefault(i => Storage.IsRefillable(i, out bool kind) && kind == battery && i.ConditionPercentage >= 99f &&
                    Movable(i, character, now) && HomeScope.MayStore(i, cabinet.Item));
                if (full == null || !cabinet.Container.Inventory.CanBePut(full)) { continue; }
                return new Move
                {
                    Item = full,
                    From = new Box { Item = refiller, Container = container, Zone = BoxOf(refiller)?.Zone ?? Zone.None },
                    To = cabinet,
                    Want = ZoneOf(full.Prefab),
                    Rotate = true
                };
            }
            return null;
        }

        private static Move FindMisplaced(Character character, double now)
        {
            // Topping up spent tanks and cells comes first: the next one to grab one gets a full one.
            if (FindRefill(character, now) is Move refill) { return refill; }
            Move best = null;
            float bestDistance = float.MaxValue;
            foreach (var from in boxes.Values)
            {
                if (from.Zone == Zone.None || from.Item.Removed || from.Item.HasTag("securecontainer".ToIdentifier()) || !from.Item.HasAccess(character)) { continue; }
                if (!from.Item.IsInteractable(character)) { continue; }
                foreach (var item in from.Container.Inventory.AllItems.ToList())
                {
                    var want = ZoneOf(item.Prefab);
                    if (want == Zone.None || want == from.Zone || Fallback(want, from.Zone)) { continue; }
                    if (!Movable(item, character, now)) { continue; }
                    // A labelled spot (the item's own cabinet type) is right wherever it is.
                    if (LabelHere(from.Container, item) >= 5f) { continue; }
                    float distance = Vector2.Distance(character.WorldPosition, from.Item.WorldPosition);
                    if (distance >= bestDistance) { continue; }
                    float currentScore = ZoneFactor(from, want) * KindFactor(from.Container, item, want) * Math.Max(LabelHere(from.Container, item), 0.5f);
                    var to = BestTarget(item, character, want, currentScore * MoveGain);
                    if (to == null) { continue; }
                    bestDistance = distance;
                    best = new Move { Item = item, From = from, To = to, Want = want };
                }
            }
            return best;
        }

        private static bool Movable(Item item, Character character, double now)
        {
            if (item.Removed || item.Illegitimate || item.IgnoreByAI(character) || !item.IsInteractable(character)) { return false; }
            if (skip.TryGetValue(item, out double until) && now < until) { return false; }
            if (placedByPlayer.ContainsKey(item) || item.HasTag(PlacedTag)) { return false; }
            if (Precious.HasHome(item) || Armory.IsIssued(item)) { return false; }
            // Turret ammo has its own shelves and its own keeper (AmmoStock).
            if (ItemCatalog.Of(item)?.TurretAmmo == true) { return false; }
            return true;
        }

        private static Box BestTarget(Item item, Character character, Zone want, float minScore)
        {
            Box best = null;
            float bestScore = minScore;
            var origin = HomeScope.Origin(item);
            foreach (var box in boxes.Values)
            {
                if (box.Zone != want || box.Mobile || box.Item.Removed || !box.Item.IsInteractable(character)) { continue; }
                if (!HomeScope.MayStore(origin, box.Item)) { continue; }
                float score = Score(box.Item, box.Container, item, character, want, withDistance: false);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = box;
                }
            }
            return best;
        }

        /// <summary>Once per second (world state refresh): the move under way finished, failed or timed out.</summary>
        internal static void Update()
        {
            if (move == null) { return; }
            double now = Timing.TotalTime;
            var job = move;
            var manager = (job.Bot?.AIController as HumanAIController)?.ObjectiveManager;
            bool running = manager != null && manager.Objectives.Contains(job.Objective) && !job.Objective.Abandon && job.Bot.IsBot && WorldState.IsAvailable(job.Bot);
            if (running && now - job.Started < MoveTimeout) { return; }
            if (running) { manager.Objectives.Remove(job.Objective); }
            move = null;
            if (job.Item.Removed) { return; }
            if (job.Item.Container == job.To.Item || job.Item.RootContainer == job.To.Item)
            {
                moved++;
                if (job.Refill) { refills++; }
                DebugConsole.NewMessage($"[CWP 收納] 歸位完成：{job.Item.Name} → {job.To.Item.Name} @ {HullName(job.To.Item.CurrentHull)}（{Name(job.To.Zone)}）", Color.LightGreen);
                return;
            }
            failedMoves++;
            // Left on the floor: the floor sweep picks it up (no 20-minute wait); in a cabinet or on the bot: leave it a while.
            bool floor = job.Item.ParentInventory == null;
            if (!floor) { skip[job.Item] = now + SkipTime; }
            string where = job.Item.GetRootInventoryOwner() == job.Bot ? "還在身上，之後收好" : job.Item.Container != null ? $"在 {job.Item.Container.Name}" : "放在地上";
            DebugConsole.NewMessage($"[CWP 收納] 歸位沒完成：{job.Bot?.Name} / {job.Item.Name}（{where}）→ {(floor ? "交給地板巡查收" : "20 分鐘內不再搬它")}", Color.Orange);
        }
    }
}
