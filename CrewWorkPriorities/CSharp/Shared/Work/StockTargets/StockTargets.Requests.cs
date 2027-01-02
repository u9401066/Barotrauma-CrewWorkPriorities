using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One approval for a named batch. A quote is neither a player order nor a reservation.</summary>
    internal static partial class StockTargets
    {
        /// <summary>Requests, cooldowns and the current visit belong to this crew and round.</summary>
        private sealed class Production
        {
            internal readonly Dictionary<string, double> Later = new Dictionary<string, double>();
            internal readonly List<Batch> Active = new List<Batch>();
            internal Batch Pending;
            internal readonly GearWishList<Batch> Wishes = new GearWishList<Batch>();
            internal double NextWish, NextGearAsk;
            internal (Character Officer, Item Ammo, WeaponInfo Gun, int Version, double Until) Prepared;
            internal double PendingUntil;
            internal bool WaitingForPlayer;
            internal double Next, NextKit, NextArmory, NextArmsReport;
            internal int Cursor, Catalog = -1;
            internal readonly Dictionary<Identifier, List<ItemPrefab>> ByTag = new Dictionary<Identifier, List<ItemPrefab>>();
            internal bool Port, Reported;
        }

        /// <summary>The offer captures a particular recipe, material quantities and equipment comparison.</summary>
        internal sealed class Batch
        {
            internal Character Owner, Maker, Courier;
            internal FabricationRecipe Recipe;
            internal Fabricator Fab;
            internal GearEntry Entry;
            internal Item Old, Output;
            internal WeaponInfo Armament;
            internal Item PreparedAmmo;
            internal Item Gun;
            internal ItemPrefab Feed;
            internal int Quality, Have, Need;
            internal readonly int Version = Config.Version;
            internal Dictionary<ItemPrefab, int> Parts;
            // Only active orders count these exact items. A bid or a question never reserves stock.
            internal List<Item> Pledged;
            internal AIObjectiveFabricate Run;
            internal BoardJob Work;
            internal double Until, IdleSince, RetryAt, ReadyAt, ReviewWishAt;
            internal Character Previous;
            internal bool Launched, CanRelay;
            internal readonly HashSet<Item> Unreachable = new HashSet<Item>();
            internal readonly List<Item> Outputs = new List<Item>();
            internal readonly HashSet<Item> Received = new HashSet<Item>();
            internal bool Medical => Entry == null && Armament == null;
            internal bool Ammunition => Armament != null && Product == Feed;
            internal ItemPrefab Product => Recipe.TargetItem;
            internal string Key => Medical ? $"med/{Product.Identifier}" : Armament == null ? $"gear/{Owner.ID}/{Entry.Key}" :
                !Ammunition ? "armory/longgun" : Gun == null ? "armory/preparation" : $"armory/ammo/{Armament.Prefab.Identifier}";

            internal string Ask(string lang)
            {
                string Name(ItemPrefab p) => GameNames.In(p.Name.Value, lang) ?? p.Name.Value;
                string cost = string.Join(", ", Parts.Select(p => $"{Name(p.Key)} ×{p.Value}"));
                string item = Name(Product);
                string why;
                if (Medical)
                {
                    why = Lines.GetIn(lang, "order.kit", "出航備藥 [item] 只有 [have]/[need]。", ("item", item), ("have", Have.ToString()), ("need", Need.ToString()));
                }
                else if (Armament != null)
                {
                    why = !Ammunition ? Lines.GetIn(lang, "order.longgun", "我和可調用的公庫都沒有長槍。現有 [ammo] 可供 [item] 使用。",
                        ("ammo", Name(Feed)), ("item", item)) :
                        Gun == null ? Lines.GetIn(lang, "order.prepareammo", "還缺長槍，也沒有 [gun] 能用的彈藥。這次先備 [item]，長槍會另行請示。",
                            ("gun", Name(Armament.Prefab)), ("item", item)) :
                        Lines.GetIn(lang, "order.spareammo", "[gun] 缺少可用備彈，建議補一批相容的 [item]。",
                            ("gun", Name(Armament.Prefab)), ("item", item));
                }
                else if (Old == null)
                {
                    why = Lines.GetIn(lang, "order.missing", "我的配裝缺 [item]，也沒有可領的現貨。", ("item", item));
                }
                else if (Entry.ReferenceWork != 0f)
                {
                    why = Lines.GetIn(lang, "order.tool", "[item] 的船體施工評分是 [new]，我的 [old] 是 [before]。評分考慮施工量、射程和耗材消耗。",
                        ("item", item), ("old", Name(Old.Prefab)), ("new", Loadout.ToolScore(Entry, Product, Quality).ToString("0.##")),
                        ("before", Loadout.ScoreItem(Entry, Old, Owner).ToString("0.##")));
                }
                else if (Old.Prefab == Product)
                {
                    why = Lines.GetIn(lang, "order.quality", "我的 [item] 品質是 [old]，這次能做出至少 [new] 級。",
                        ("item", item), ("old", Old.Quality.ToString()), ("new", Quality.ToString()));
                }
                else if (Entry.PreferValue)
                {
                    why = Lines.GetIn(lang, "order.value", "按配裝估值，[item] 比我的 [old] 高（[new] 對 [before]）。",
                        ("item", item), ("old", Name(Old.Prefab)), ("new", Value(Product, Quality).ToString()), ("before", Value(Old.Prefab, Old.Quality).ToString()));
                }
                else
                {
                    why = Lines.GetIn(lang, "order.rank", "我的職務配裝優先選 [item]，我現在用的是 [old]。", ("item", item), ("old", Name(Old.Prefab)));
                }
                return Lines.GetIn(lang, "order.ask", "[why] 材料足夠（[parts]）。要做 [item] ×[n] 嗎？",
                    ("why", why), ("parts", cost), ("item", item), ("n", Math.Max(1, Recipe.Amount).ToString()));
            }
        }

        private static bool MayRequest => Config.Enabled && Config.IsAuthority && BoardJobs.Wave2 &&
            ShipMode.Gate(ShipGate.Chores) && ShipMode.Gate(ShipGate.Calm) && !Speech.Policy.InCrisis;

        private static bool OnShip(Character c) => Config.IsManagedBot(c) &&
            c.Inventory != null && WorldState.IsCrewSub(c.Submarine);

        private static bool Aboard(Character c) => OnShip(c) && WorldState.IsAvailable(c);

        private static bool GearOn => Fixes.HomeCraft.On && Fixes.GearOrders.On;
        private static bool InScope(Batch q) => q.Version == Config.Version && BoardJobs.Wave2 && Aboard(q.Owner) &&
            (q.Medical ? MedicalCrafting.AskAtPort && MedicalKnowledge.Settings.Craft : GearOn && (q.Armament == null || ArmsOfficer(q.Owner)));

        private static bool Current(Batch q) => InScope(q) && MayRequest && (!q.Medical || MedicalCrafting.PortReady);

        /// <summary>Each single piece of gear belongs to its own requester. Shared kits and multi-output runs keep the product lock.</summary>
        internal static bool Independent(bool sameOwner, bool sameMachine, bool sameProduct, bool bothSingle) =>
            !sameOwner && !sameMachine && (!sameProduct || bothSingle);

        private static bool SingleGear(Batch q) => q.Entry != null && q.Recipe.Amount == 1;

        private static bool Vacant(Production p, Batch q) => p.Active.All(a => (a.Armament == null || q.Armament == null) &&
            Independent(a.Owner == q.Owner, a.Fab == q.Fab, a.Product == q.Product, SingleGear(a) && SingleGear(q)));

        private static bool Occupied(Character owner) => Mine.production.Active.Any(a => a.Owner == owner);

        /// <summary>Allow another eligible human if the captain's client cannot display a prompt.</summary>
        private static Character Respondent() => CargoSpace.PickPlayer(aboard: true, canAnswer: CrewDecisions.CanShow);

        /// <summary>One kit at a time and one crew member per look. Never commandeer control from an unsupported client.</summary>
        private static void CheckRequests(double now)
        {
            var p = Mine.production;
            if (p.Port != MedicalCrafting.AtPort)
            {
                p.Port = MedicalCrafting.AtPort;
                p.Pending = null;
                p.WaitingForPlayer = false;
                if (p.Port) { MedicalCrafting.NewVisit(); }
                p.Reported = false;
                p.NextKit = 0;
                if (p.Port) { p.Later.Clear(); p.Wishes.NewVisit(now); }
            }
            FollowProduction(p, now);
            UpdateWishes(p, now);
            if (p.Pending != null && (now >= p.PendingUntil || !InScope(p.Pending))) { p.Pending = null; }
            if (now < p.Next || !MayRequest || CrewDecisions.Busy) { return; }
            p.Next = now + 8;
            bool review = MedicalCrafting.PortReady && now >= p.NextKit;
            if (p.Pending == null && !review && !GearOn) { return; }
            var player = Respondent();
            if (p.Pending == null && player == null && !review) { return; }
            Batch q = p.Pending;
            if (q != null && player == null) { return; }
            var crew = Crafters().Where(Aboard).ToList();
            if (crew.Count == 0) { return; }
            if (q != null && (!Vacant(p, q) || !Confirm(q))) { p.Pending = q = null; p.NextKit = 0; }
            if (q == null && review && crew.FirstOrDefault(c => !Occupied(c) && MedicalCrafting.CanReview(c)) is Character medic)
            {
                p.NextKit = now + 45;
                q = CheckKit(medic, p, now);
            }
            if (q?.Medical == true && p.Pending == null)
            {
                p.Pending = q;
                p.PendingUntil = now + 120;
                MedicalCrafting.HoldKit(q.Product.Identifier);
            }
            if (player == null)
            {
                if (q != null && !p.WaitingForPlayer) { Journal.Note(Tag, $"{q.Product.Name} 待核准，未找到可答覆的玩家，稍後重試"); }
                p.WaitingForPlayer = q != null;
                return;
            }
            p.WaitingForPlayer = false;
            if (q == null && GearOn && Armory.Settings.Enabled && now >= p.NextArmory)
            {
                p.NextArmory = now + 45;
                q = ArmoryOrder(crew, now);
            }
            if (q == null && GearOn && now >= p.NextGearAsk) { q = OfferWish(p, now); }
            if (q == null || !Vacant(p, q)) { return; }
            bool Valid() => Mine.production == p && Vacant(p, q) && Current(q) && player == Respondent() &&
                (q.Entry == null || p.Wishes.Offered == q) &&
                (!q.Medical || (p.Pending == q && MedicalCrafting.CanReview(q.Owner)));
            void Interrupted()
            {
                if (q.Entry == null) { p.Next = GameClock.Now + 20; return; }
                p.Wishes.End(q);
                p.NextGearAsk = GameClock.Now + 20;
            }
            bool asked = CrewDecisions.Ask(q.Medical ? "medorders" : "gearorders", q.Owner, q.Ask, Valid,
                choice =>
                {
                    if (Valid()) { AnswerBatch(q, choice); }
                    if (q.Entry != null) { p.Wishes.End(q); }
                }, recipient: player, interrupted: Interrupted);
            if (!asked && q.Entry != null) { Interrupted(); }
        }

        internal static bool AllowsBatch(byte choice, Func<bool> stillValid) => choice == 1 && stillValid();

        /// <summary>Only a yes can create work. Declines last this visit, a skip or timeout defers that need.</summary>
        internal static bool AnswerBatch(Batch q, byte choice)
        {
            var p = Mine.production;
            double now = GameClock.Now;
            if (q == null || !Vacant(p, q) || !Current(q) || choice < 1 || choice > 3 || p.Later.GetValueOrDefault(q.Key) > now) { return false; }
            if (p.Pending == q) { p.Pending = null; }
            if (q.Entry != null)
            {
                if (!p.Wishes.Ready(q.Owner.ID, q.Entry.Key, q.Product.Identifier.Value, now)) { return false; }
                p.Wishes.Remember(q.Owner.ID, q.Entry.Key, q.Product.Identifier.Value, choice, now, Fixes.GearWishDelay.Value);
                p.NextGearAsk = now + 30;
            }
            else
            {
                p.Next = now + 30;
                p.Later[q.Key] = choice == 2 ? double.PositiveInfinity : now + 180;
            }
            if (q.PreparedAmmo != null && choice != 1) { ReleasePreparation(p); }
            if (q.Medical && choice != 1) { MedicalCrafting.HoldKit(q.Product.Identifier); }
            if (!AllowsBatch(choice, () => Confirm(q, approve: true)))
            {
                if (choice == 1) { Report(q.Owner, Lines.Get("order.changed", "[item] 的需求或製作條件有變，這次先不做。", ("item", q.Product.Name.Value))); }
                return false;
            }
            q.Until = now + 240;
            p.Active.Add(q);
            Journal.Note(Tag, $"{q.Owner.Name} 請製 {q.Product.Name}，已核准一批，等待派工");
            return true;
        }

        private static void Report(Character who, string words)
        {
            if (who == null || who.Removed || who.IsDead) { return; }
            Speech.Say(who, Talk.Report, Topic.Work, words, "cwporderstatus", 0f);
        }

        /// <summary>Surface the first actionable shortage. Even without a free machine the medic can report the count.</summary>
        private static Batch CheckKit(Character medic, Production p, double now)
        {
            var fabs = OurFabs();
            var kit = MedicalCrafting.PortKit(fabs);
            if (kit.Count == 0) { return null; }
            var low = kit.Where(k => k.Have < k.Need).OrderBy(k => (float)k.Have / k.Need).ToList();
            var free = FreeMachines(fabs);
            if (low.Count > 0 && free.Count > 0)
            {
                foreach (var t in MedicalCrafting.PortBatches(medic, fabs))
                {
                    var q = new Batch { Owner = medic, Recipe = t.Recipe, Have = t.Have, Need = t.Need };
                    if (p.Later.GetValueOrDefault(q.Key) > now || p.Active.Any(a => a.Product == q.Product) || !Quote(q, free, new[] { medic }, t.Limits)) { continue; }
                    p.Reported = true;
                    Journal.Note(Tag, $"{medic.Name} 盤點 {kit.Count} 項備藥，缺 {low.Count} 項，請示 {q.Product.Name} {q.Have}/{q.Need}");
                    return q;
                }
            }
            if (p.Reported) { return null; }
            p.Reported = true;
            var list = string.Join(", ", low.Take(3).Select(t => $"{Name(t.Item)} {t.Have}/{t.Need}"));
            Journal.Note(Tag, $"{medic.Name} 盤點 {kit.Count} 項備藥，缺 {low.Count} 項 {list}");
            string words = low.Count == 0 ? Lines.Get("order.stocked", "出航備藥清點完畢，[n] 項都足夠。", ("n", kit.Count.ToString())) :
                Lines.Get("order.short", "出航備藥有 [n] 項不足，包括 [items]。目前沒有能直接開工的批次。", ("n", low.Count.ToString()), ("items", list));
            Speech.Say(medic, Talk.Report, Topic.Work, words, "cwpkitreview", 90f);
            return null;
        }
    }
}
