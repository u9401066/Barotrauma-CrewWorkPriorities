using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One optional offer per crew and round, bound to the actual minerals seen growing outside.</summary>
    internal static partial class DeconBins
    {
        private static readonly Identifier OreTag = "ore".ToIdentifier();
        private static readonly Identifier Exclusive = "cwphomeonly".ToIdentifier();
        private static readonly Identifier Secure = "securecontainer".ToIdentifier();

        /// <summary>The player is asked about these objects and this yield only. No substitute of the same kind.</summary>
        private sealed class OreBatch
        {
            internal Item[] Items;
            internal Item Cabinet;
            internal Deconstructor Machine;
            internal ItemPrefab Product;
            internal Dictionary<ItemPrefab, int> Yields;
            internal double Until;
            internal int Index;
            internal BoardJob Job;
            internal AIObjectiveSalvage Run;
            internal Character Worker;
            internal HashSet<Item> Before;
            internal readonly int Version = Config.Version;

            internal string Question(string lang)
            {
                string Name(ItemPrefab p) => GameNames.In(p.Name.Value, lang) ?? p.Name.Value;
                var outputs = string.Join(", ", Yields.Select(pair => $"{Name(pair.Key)} ×{pair.Value * Items.Length}"));
                return Lines.GetIn(lang, "choice.ore", "這批 [ore] 有 [count] 塊，可以拆出 [products]。要我拿去拆成原料嗎？",
                    ("ore", Name(Items[0].Prefab)), ("count", Items.Length.ToString()), ("products", outputs));
            }
        }

        private static bool OreEnabled => Config.Enabled && Config.IsAuthority && Fixes.Requests.On && Fixes.DeconBin.On && BoardJobs.Wave2;

        private static bool QuietForOre => OreEnabled && ShipMode.Gate(ShipGate.Chores) && ShipMode.Gate(ShipGate.Calm) &&
            !Speech.Policy.InCrisis && !BulkHaul.OnDeconBin && Waiting == 0;

        /// <summary>Only a working, public cabinet. A designated bin keeps its own independent orders.</summary>
        private static bool OreCabinet(Item box)
        {
            if (box == null || box.ParentInventory != null || !Storage.IsStorage(box) || WhyNotBin(box) != null) { return false; }
            var container = box.GetComponent<ItemContainer>();
            return container.Inventory?.Locked == false && container.RequiredItems.Count == 0 && box.Condition > 0f &&
                !box.HasTag(Tags.IgnoredByAI) && !box.OrderedToBeIgnored && !box.HasTag(Tags.DontTakeItems) &&
                !box.HasTag(Tags.DontTakeItemsUnlessEmergency) && !box.HasTag(Exclusive) && !box.HasTag(Secure) &&
                !Storage.PlayerHome(box) && !TakeGate.Keeps(box) && !Storage.CargoRack(box) && !Storage.IsSalePile(box) &&
                !IsBin(box) && !box.HasTag(Empties.BinTag) && !StockTargets.PlayerAt(box) && !Hazards.CarriesSource(box);
        }

        /// <summary>Mining missions count unmarked ore at round end. Exclude the whole requested kind, even if in surplus.</summary>
        private static bool MissionOre(Identifier id)
        {
            if (GameMain.GameSession?.Missions is IEnumerable<Mission> missions)
            {
                foreach (var mission in missions)
                {
                    if (mission is MineralMission mining && mining.resourceAmounts.ContainsKey(id)) { return true; }
                }
            }
            return false;
        }

        private static bool FreeOre(Item item, Character worker = null) =>
            !item.Removed && item.Prefab.Tags.Contains(OreTag) && item.AllowDeconstruct && !item.Prefab.RandomDeconstructionOutput &&
            item.OwnInventory == null && item.Quality == 0 && !item.NonInteractable && !item.OrderedToBeIgnored &&
            !item.HasTag(Tags.IgnoredByAI) && !item.HasTag(Tags.DontTakeItems) && !item.HasTag(Tags.DontTakeItemsUnlessEmergency) &&
            !HomeScope.NotOurs(item) && HomeScope.SalvageOrigin(item) == HomePlace.Sub && !MissionOre(item.Prefab.Identifier) &&
            !ItemBans.Banned(item.Prefab) && !Precious.IsPrecious(item) && !Storage.PlayerPlaced(item) && !Ownership.PlayerTouched(item) &&
            !TakeGate.Keeps(item) && !Item.DeconstructItems.Contains(item) && Storage.MayOffer(item, GameClock.Now, out _, put: false) &&
            !Outfit.Claimed(item, worker) && !Hazards.CarriesSource(item) && item.GetComponent<Holdable>()?.Attached != true &&
            StockTargets.Reserved(item.Prefab.Identifier.Value) == 0;

        /// <summary>Consider only complete, deterministic recipes. A change of condition cannot silently change the quoted output.</summary>
        private static Dictionary<ItemPrefab, int> OreYield(Item item, Deconstructor machine)
        {
            var result = new Dictionary<ItemPrefab, int>();
            float share = item.MaxCondition > 0f ? item.Condition / item.MaxCondition : 0f;
            foreach (var d in item.Prefab.DeconstructItems)
            {
                if (!d.IsValidDeconstructor(machine.Item)) { continue; }
                if (d.RequiredOtherItem.Length > 0 || share < d.MinCondition || share > d.MaxCondition || d.Amount < 1 ||
                    !ItemPrefab.Prefabs.TryGet(d.ItemIdentifier, out var product)) { return null; }
                result[product] = result.GetValueOrDefault(product) + d.Amount;
            }
            return result.Count == 0 ? null : result;
        }

        private static bool OreReady(OreBatch batch, Item item, Character worker)
        {
            var box = batch.Cabinet;
            var machine = batch.Machine;
            var station = machine.Item;
            if (batch.Version != Config.Version || !QuietForOre || !OreCabinet(box) || !FreeOre(item, worker) ||
                (item.Container != box && (worker == null || item.GetRootInventoryOwner() != worker)) ||
                item.Submarine != box.Submarine || station.Removed || station.Condition <= 0f || station.Submarine != box.Submarine ||
                station.NonInteractable || station.OrderedToBeIgnored || station.HasTag(Tags.IgnoredByAI) || TakeGate.Keeps(station) ||
                HomeScope.NotOurs(station) || StockTargets.PlayerAt(station) || PlayerTouch.Since(station, GameClock.Now) < Fixes.PlayerHold.Value ||
                AIObjectiveSalvage.WhyNot(machine, item, batch.Product) != null) { return false; }
            if (worker != null && (!Config.IsManagedBot(worker) || worker.Submarine != box.Submarine ||
                (item.Container == box && !MayFetch(worker, item)) ||
                !box.HasAccess(worker) || !box.IsInteractable(worker) || !station.HasAccess(worker) || !station.IsInteractable(worker))) { return false; }
            foreach (var product in batch.Yields.Keys)
            {
                if (!machine.OutputContainer.Inventory.CanProbablyBePut(product, product.Health)) { return false; }
            }
            return true;
        }

        /// <summary>All objects keep their prefab. Require every output row to still be valid for this item.</summary>
        private static bool Quoted(OreBatch batch, Item item, Character worker = null)
        {
            if (!OreReady(batch, item, worker) || item.Prefab != batch.Items[0].Prefab) { return false; }
            float share = item.MaxCondition > 0f ? item.Condition / item.MaxCondition : 0f;
            foreach (var d in item.Prefab.DeconstructItems)
            {
                if (d.IsValidDeconstructor(batch.Machine.Item) && (share < d.MinCondition || share > d.MaxCondition)) { return false; }
            }
            return true;
        }

        private static OreBatch OfferOre(IEnumerable<Item> returned)
        {
            foreach (var group in returned.Where(i => !i.Removed && i.Container != null && OreCabinet(i.Container) && FreeOre(i))
                .GroupBy(i => (i.Container, i.Prefab)))
            {
                var items = group.Take(4).ToArray();
                if (items.Length < 2) { continue; }
                foreach (var machine in Machines())
                {
                    var yields = OreYield(items[0], machine);
                    if (yields == null) { continue; }
                    var batch = new OreBatch { Items = items, Cabinet = items[0].Container, Machine = machine, Product = yields.Keys.First(), Yields = yields };
                    if (items.All(i => Quoted(batch, i))) { return batch; }
                }
            }
            return null;
        }

        /// <summary>A refusal or skip spends the offer. An outdated yes neither starts work nor spends a fresh offer.</summary>
        private static bool AnswerOre(OreBatch batch, byte answer)
        {
            if (answer == 2 || answer == 3) { return true; }
            if (answer != 1 || Mine.oreRun != null || !batch.Items.All(i => Quoted(batch, i))) { return false; }
            batch.Until = GameClock.Now + 300.0;
            Mine.oreRun = batch;
            return true;
        }

        /// <summary>Rank only crew who can see the question, both on first contact and at approval.</summary>
        private static Character OreRespondent() => CargoSpace.PickPlayer(aboard: true, canAnswer: CrewDecisions.CanShow);

        /// <summary>Reconsider after a lost visit. Only a reply or a visible timeout spends the round's offer.</summary>
        internal static void OreJobs(double now)
        {
            var crew = Mine;
            if (crew.oreRun != null) { PublishOre(crew.oreRun); return; }
            if (crew.oreAsked || now < crew.oreNext || !OreEnabled) { return; }
            crew.oreNext = now + 15.0;
            if (ItemScan.Of(ScanBucket.Deconstructor).Count == 0) { return; }
            foreach (var ore in ItemScan.Tagged(OreTag))
            {
                if (!ore.Removed && ore.Submarine == null && Escort.IsAttachedMineral(ore)) { crew.oreOutside.Add(ore); }
            }
            if (crew.oreOutside.Count < 2 || CrewDecisions.Busy || !QuietForOre) { return; }
            var player = OreRespondent();
            if (player == null) { return; }
            var batch = OfferOre(crew.oreOutside);
            if (batch == null) { return; }
            double checkedAt = now;
            bool Valid()
            {
                if (Mine != crew || !OreEnabled) { return false; }
                double time = GameClock.Now;
                if (time - checkedAt < 1.0) { return true; }
                checkedAt = time;
                return player == OreRespondent() && batch.Items.All(i => Quoted(batch, i));
            }
            void Decide(byte choice)
            {
                if (Mine != crew || player != OreRespondent()) { return; }
                if (!AnswerOre(batch, choice)) { return; }
                crew.oreAsked = true;
                crew.oreOutside.Clear();
            }
            CrewDecisions.Ask("ore", null, batch.Question, Valid, Decide, recipient: player,
                interrupted: () => crew.oreNext = GameClock.Now + 15.0);
        }

        /// <summary>At most one live chore for a batch. Once the machine has started, let its own watchdog finish.</summary>
        private static bool OreWanted(OreBatch batch, Item item) => Mine.oreRun == batch && batch.Items[batch.Index] == item &&
            (batch.Run?.Started == true || (GameClock.Now < batch.Until && Quoted(batch, item, batch.Worker)));

        private static bool MayFetch(Character bot, Item item) => !item.Removed && !item.IgnoreByAI(bot) &&
            !bot.IsItemTakenBySomeoneElse(item) && bot.Inventory?.CanBePut(item, InvSlotType.Any) == true;

        /// <summary>After pickup, appraise the trip to the machine. Never ask for another pickup while the machine runs.</summary>
        private static Appraisal OreTrip(OreBatch batch, Item item, Character bot)
        {
            if (batch.Worker != null && batch.Worker != bot) { return Appraisal.Blocked("已有人在加工"); }
            var station = batch.Machine.Item;
            if (station.Removed || bot.Submarine != station.Submarine || !station.HasAccess(bot) || !station.IsInteractable(bot))
            {
                return Appraisal.Blocked("無法取用解構機");
            }
            if (batch.Run?.Started == true || (!item.Removed && item.GetRootInventoryOwner() == bot))
            {
                return BoardJobs.ChoreAppraisal(bot, station.CurrentHull, item.Prefab.DeconstructTime, WorkClass.Upkeep);
            }
            if (!batch.Cabinet.HasAccess(bot) || !batch.Cabinet.IsInteractable(bot) || !MayFetch(bot, item)) { return Appraisal.Blocked("無法取用礦石"); }
            return BoardJobs.ChoreAppraisal(bot, batch.Cabinet.CurrentHull, item.Prefab.DeconstructTime, WorkClass.Upkeep, item.ID);
        }

        private static void PublishOre(OreBatch batch)
        {
            var item = batch.Items[batch.Index];
            if (!OreWanted(batch, item))
            {
                Mine.oreRun = null;
                if (batch.Job != null) { BoardJobs.Withdraw(batch.Job.Offer.Key, "礦石加工許可已失效"); }
                return;
            }
            batch.Job ??= new BoardJob
            {
                Group = "庫存",
                Offer = BoardJobs.ChoreOffer(item.ID, (int)ErrandSource.OreChoice, $"礦石加工：{item.Name}", Audit.Mechanism.Stock, 1f,
                    WorkClass.Upkeep, batch.Cabinet.CurrentHull, needs: WorkNeeds.BothHands),
                Appraise = (bot, offer) => OreTrip(batch, item, bot),
                Wanted = () => OreWanted(batch, item),
                ActFor = bot => FetchOre(batch, item, bot),
                Closed = (bot, cause, why) => FinishOre(batch, item, bot)
            };
            BoardJobs.Publish(batch.Job);
        }

        private static Actuation FetchOre(OreBatch batch, Item item, Character bot)
        {
            if (batch.Run != null || bot.AIController is not HumanAIController ai || !OreWanted(batch, item) ||
                !Quoted(batch, item, bot)) { return null; }
            var objective = new AIObjectiveSalvage(bot, ai.ObjectiveManager, batch.Machine, item, batch.Product)
            {
                Permit = () => OreWanted(batch, item)
            };
            var trip = new TripInfo(GearKind.Craft, $"拆{item.Name}", Fixes.HomeJobPriority.Value, Cond.Peace);
            var act = BoardJobs.Carry(bot, objective, trip);
            if (act == null) { return null; }
            batch.Run = objective;
            batch.Worker = bot;
            batch.Before = new HashSet<Item>(bot.Inventory.AllItems);
            return act;
        }

        private static void FinishOre(OreBatch batch, Item item, Character bot)
        {
            if (Mine.oreRun != batch || batch.Items[batch.Index] != item) { return; }
            if (batch.Run?.Started != true || !item.Removed) { Mine.oreRun = null; return; }
            if (bot?.AIController is HumanAIController ai)
            {
                foreach (var made in bot.Inventory.AllItems.Where(i => i.Prefab == batch.Product && !batch.Before.Contains(i)).ToList())
                {
                    ai.StoreItem(made);
                }
            }
            batch.Index++;
            if (batch.Index == batch.Items.Length) { Mine.oreRun = null; return; }
            batch.Job = null;
            batch.Run = null;
            batch.Worker = null;
            batch.Before = null;
        }
    }
}
