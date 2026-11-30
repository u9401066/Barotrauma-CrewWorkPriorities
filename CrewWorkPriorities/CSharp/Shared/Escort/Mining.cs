using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 採礦 (order "cwpmine"): a bot goes out on its own to mine, without anyone to escort. "Near me" covers the minerals
    /// around where the order was given, "Around the sub" those close to the hull. It's a haul (<see cref="AIObjectiveHaul"/>)
    /// whose list refills itself: aboard it makes room, takes a cutter with a full tank, a fresh tank for its suit, a
    /// spare and a bag; outside it cuts and picks up until it's full, brings the ore home, puts it away, tops up and
    /// goes again, until nothing is left. A hostile close by or running low on air sends it home first. The haul order
    /// on a mineral still stuck to the rock mines that one (and its like next to it) the same way.
    /// </summary>
    internal static class Mining
    {
        internal static readonly Identifier OrderId = "cwpmine".ToIdentifier();
        private static readonly Identifier SubOption = "sub".ToIdentifier();

        /// <summary>&lt;Mining&gt;: the mining order.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>"Near me": this far from where the order was given (pixels; set in metres).</summary>
            public static float Range = 3000f;
            /// <summary>"Around the sub": this far from its hull.</summary>
            public static float SubRange = 5000f;
            /// <summary>A hostile this close to the miner: home first.</summary>
            public static float SafeDistance = 2000f;
            /// <summary>Free places it sets out with.</summary>
            public static int FreeSlots = 8;
            /// <summary>Plants too (picked by hand, no tool needed).</summary>
            public static bool Plants = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Range = r.Float("range", 30f, 5f, 150f) * 100f;
                SubRange = r.Float("subrange", 50f, 5f, 150f) * 100f;
                SafeDistance = r.Float("safedistance", 20f, 0f, 100f) * 100f;
                FreeSlots = r.Int("freeslots", 8, 0, 30);
                Plants = r.Bool("plants", true);
            }
        }

        internal static AIObjective Create(Character bot, AIObjectiveManager manager, Order order, float priorityModifier)
        {
            if (!Settings.Enabled) { return null; }
            var haul = new AIObjectiveHaul(bot, manager, priorityModifier);
            if (Haul.Running(Haul.Mines, bot) is AIObjectiveHaul old) { haul.TakeOver(old); }
            Haul.Mines[bot] = haul;
            var giver = order.OrderGiver;
            bool sub = order.Option == SubOption || giver == null || giver.Removed;
            Vector2 at = giver?.WorldPosition ?? Vector2.Zero;
            haul.Mine(giver, sub
                ? i => OutsideHull(i.WorldPosition) < Settings.SubRange
                : i => Vector2.DistanceSquared(i.WorldPosition, at) < Settings.Range * Settings.Range,
                sub ? $"潛艇周圍 {Settings.SubRange / 100f:0} 公尺內" : $"{giver.DisplayName}附近 {Settings.Range / 100f:0} 公尺內");
            return haul;
        }

        /// <summary>How far outside our main sub's outline (0 inside it).</summary>
        private static float OutsideHull(Vector2 position)
        {
            var sub = Submarine.MainSub;
            if (sub == null) { return float.MaxValue; }
            Vector2 d = position - sub.WorldPosition;
            float dx = Math.Max(Math.Abs(d.X) - sub.Borders.Width / 2f, 0f);
            float dy = Math.Max(Math.Abs(d.Y) - sub.Borders.Height / 2f, 0f);
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        // ---------------- which minerals ----------------

        private const double ScanInterval = 10.0;
        private static readonly List<Item> minerals = new List<Item>();
        private static double nextScan;

        public static void Reset()
        {
            minerals.Clear();
            nextScan = 0;
        }

        /// <summary>Every mineral in the level, stuck to the rock or cut loose.</summary>
        internal static IEnumerable<Item> Minerals()
        {
            double now = Timing.TotalTime;
            if (now >= nextScan)
            {
                nextScan = now + ScanInterval;
                minerals.Clear();
                minerals.AddRange(Item.ItemList.Where(Escort.IsMineral));
            }
            return minerals.Where(i => !i.Removed && i.ParentInventory == null && i.CurrentHull == null && (i.Submarine == null));
        }

        /// <summary>Deeper than the suit it wears can take.</summary>
        internal static bool TooDeep(Character bot, Item item) =>
            !bot.IsImmuneToPressure && bot.CurrentHull == null && Level.Loaded != null &&
            Level.Loaded.GetRealWorldDepth(item.WorldPosition.Y) > bot.PressureProtection;

        internal static Character Threat(Character bot)
        {
            float range = Settings.SafeDistance;
            if (range <= 0f) { return null; }
            return Character.CharacterList.FirstOrDefault(c => c.Enabled && !c.IsIncapacitated && WorldState.IsHostile(c) && c.CurrentHull == null &&
                Vector2.DistanceSquared(c.WorldPosition, bot.WorldPosition) < range * range);
        }
    }

    /// <summary>The mining side of a haul: what to mine, getting ready aboard, staying safe, cutting.</summary>
    internal sealed partial class AIObjectiveHaul
    {
        private const double RefillInterval = 5.0;
        private const double ReadyInterval = 2.0;
        private const float SuitTankGood = 60f;
        private const float TankLow = 30f;
        private const float SpareGood = 50f;
        private const float CutRange = 600f;
        private const float TravelTimeout = 120f;
        /// <summary>With a hostile about: aboard this long before looking again, at most this often without getting anything.</summary>
        private const double ThreatWait = 30.0;
        private const int MaxThreatWaits = 8;
        /// <summary>Out this long is a trip (in a hatch it bobs in and out).</summary>
        private const double TripTime = 5.0;

        /// <summary>Fills the list by itself (the mining order); null: only what was ordered.</summary>
        private Func<Item, bool> site;
        private string siteLabel;
        private double nextRefill, nextReadyCheck, waitUntil, outSince;
        private int threatWaits, mined, trips;
        private bool goHome, ready;
        private string homeReason;
        private readonly HashSet<string> skipped = new HashSet<string>();
        private readonly List<Item> clutter = new List<Item>();
        private AIObjective prepare;
        private string preparing;
        private AIObjectiveGather cut;
        private Item cutTarget;
        /// <summary>Cutting tools aboard are no use (no fuel for them, all gone): only plants this time.</summary>
        private bool plantsOnly;

        internal bool IsMining => site != null || queue.Any(Escort.IsAttachedMineral);

        /// <summary>Put away to make room for the ore: not restocked until the order is over.</summary>
        private readonly HashSet<Item> leftBehind = new HashSet<Item>();
        internal bool LeftBehind(CarryEntry entry) => leftBehind.Any(entry.Matches);

        internal void Mine(Character orderGiver, Func<Item, bool> where, string label)
        {
            giver = orderGiver;
            site = where;
            siteLabel = label;
            Refill(Timing.TotalTime);
            int plants = queue.Count(Gathering.ByHand);
            Haul.Log(character, $"接到採礦：{label}，找到 {queue.Count(Escort.IsAttachedMineral) - plants} 個礦{(plants > 0 ? $"、{plants} 株植物（徒手採）" : "")}{(queue.Count >= Haul.MaxQueue ? "（先排這些，採完再找）" : "")}");
            Speech.Say(character, Talk.Report, Topic.Escort, queue.Count > 0 ? $"好，我去採{label}的{(plants == queue.Count ? "植物" : plants > 0 ? "礦和植物" : "礦")}。" : $"{label}沒有看到礦。", $"cwpmine{character.ID}", 10f);
        }

        /// <summary>The nearest minerals of the site nobody else is after.</summary>
        private void Refill(double now)
        {
            if (site == null || now < nextRefill || queue.Count >= Haul.MaxQueue / 2) { return; }
            nextRefill = now + RefillInterval;
            var found = Mining.Minerals()
                .Where(i => site(i) && (Mining.Settings.Plants || !Gathering.ByHand(i)) && (!plantsOnly || Gathering.ByHand(i) || Haul.Loose(i)) && !queue.Contains(i) && !(failed.TryGetValue(i, out double until) && now < until) && !Haul.TargetedByOther(i, character))
                .OrderBy(i => Vector2.DistanceSquared(i.WorldPosition, character.WorldPosition))
                .Take(Haul.MaxQueue - queue.Count).ToList();
            queue.AddRange(found);
        }

        /// <summary>
        /// Before anything else on a mining trip: home when it isn't safe or the air runs low, ready before it sets out.
        /// True: handled this frame.
        /// </summary>
        private bool MiningStep(double now, float deltaTime)
        {
            Refill(now);
            if (!Aboard)
            {
                if (outSince <= 0.0) { outSince = now; }
                if (now - outSince > TripTime) { ready = false; }
                if (!goHome && Mining.Threat(character) is Character enemy) { HeadHome($"{enemy.DisplayName} 離 {Vector2.Distance(enemy.WorldPosition, character.WorldPosition) / 100f:0} 公尺", now, danger: true); }
                if (!goHome && DivingGear.WornDivingGear(character, out float level) != null && level < TankLow)
                {
                    var spare = Escort.SpareTank(character, SpareGood);
                    if (spare != null && Escort.SwapTank(character, character, spare) is string done) { Haul.Log(character, $"氧氣剩 {level:0}% → {done}"); }
                    else { HeadHome($"氧氣剩 {level:0}%", now, danger: false); }
                }
                if (!goHome) { return false; }
                ClearJobs(home);
                Return();
                return true;
            }
            outSince = 0.0;
            if (goHome)
            {
                goHome = false;
                ready = false;
                nextReadyCheck = 0;
            }
            // Ore first into the cabinets, then out again.
            if (carried.Count > 0) { return false; }
            if (!queue.Any(i => Fetchable(i))) { return false; }
            // One wait at a time: this still runs for a few frames until the priority of 0 takes effect.
            if (now >= waitUntil && (Mining.Threat(character) is Character threat ? threat.DisplayName : WorldState.InCombat || WorldState.Boarded ? "戰鬥中" : null) is string danger)
            {
                homeReason = danger;
                if (++threatWaits > MaxThreatWaits)
                {
                    Finish($"外面一直不安全（{homeReason}）");
                    return true;
                }
                waitUntil = now + ThreatWait;
                Haul.Log(character, $"外面還不安全（{danger}）→ {ThreatWait:0} 秒後再看（第 {threatWaits}/{MaxThreatWaits} 次）");
            }
            if (now < waitUntil)
            {
                ready = false;
                ClearJobs(null);
                return true;
            }
            if (ready) { return false; }
            return Prepare(now);
        }

        /// <param name="danger">Something out there to wait for; otherwise it goes again as soon as it's ready.</param>
        private void HeadHome(string reason, double now, bool danger)
        {
            goHome = true;
            if (danger)
            {
                homeReason = reason;
                waitUntil = now + ThreatWait;
            }
            Haul.Log(character, $"{reason} → 先回船（帶著 {carried.Count} 件），之後再繼續", Color.Orange);
            Speech.Say(character, Talk.Report, Topic.Escort, $"{reason}，我先回船上。", $"cwpminehome{character.ID}", 60f);
        }

        // ---------------------------------------------------------------- aboard: getting ready

        /// <summary>
        /// One thing at a time: room (what it doesn't need out there goes to the cabinets), a bag, the cutter and its
        /// tank, a good tank in the suit it wears, a spare. Without a cutter there is no mining; the rest is optional.
        /// </summary>
        private bool Prepare(double now)
        {
            if (prepare != null && subObjectives.Contains(prepare))
            {
                ClearJobs(prepare);
                return true;
            }
            prepare = null;
            if (suitUp != null && subObjectives.Contains(suitUp))
            {
                ClearJobs(suitUp);
                return true;
            }
            if (now < nextReadyCheck) { return true; }
            nextReadyCheck = now + ReadyInterval;
            ClearJobs(null);
            if (character.Inventory is not CharacterInventory inv) { return false; }

            if (ClearOut("space")) { return true; }
            if (!skipped.Contains("bag") && Outfit.FindBag(character, now, queue.FirstOrDefault(Escort.IsAttachedMineral)?.Prefab ?? Outfit.Ore) is Item bag)
            {
                skipped.Add("bag");
                Haul.Log(character, $"背上 {bag.Name}（能裝礦的格子 {Outfit.Room(bag, Outfit.Ore)} 格）");
                Outfit.Reserve(bag, character, 90.0);
                return Start("背包", new AIObjectiveChangeClothes(character, objectiveManager, bag, InvSlotType.Bag));
            }
            // Only minerals need a tool; plants are picked by hand.
            Item cutter = null;
            if (queue.Any(i => Escort.IsAttachedMineral(i) && !Gathering.ByHand(i)))
            {
                if (PrepareCutter(now, out cutter)) { return true; }
                if (cutter == null && !queue.Any(i => Fetchable(i))) { return true; }
            }
            // The suit before its tank: that's the one to check.
            if (SuitUp()) { return true; }
            if (!skipped.Contains("suittank") && DivingGear.WornDivingGear(character, out float level) is Item gear && level < SuitTankGood && gear.GetComponent<ItemContainer>() is ItemContainer suit)
            {
                skipped.Add("suittank");
                return Start("潛水裝的氧氣瓶", Tank(suit, 80f, i => i.HasTag(Tags.OxygenSource)));
            }
            if (!skipped.Contains("spare") && Escort.SpareTank(character, SpareGood) == null)
            {
                skipped.Add("spare");
                return Start("備用氧氣瓶", new AIObjectiveGetItem(character, Tags.OxygenSource, objectiveManager, equip: false)
                {
                    AllowStealing = false,
                    SpeakIfFails = false,
                    ItemFilter = i => i.GetRootInventoryOwner() == character || (i.ConditionPercentage >= 80f && TaskSpawner.IsRestockSource(i, character) &&
                        (i.Container == null || i.Container.GetComponent<Pickable>() == null))
                });
            }
            // The cutter, the tanks and the bag took some of the room again.
            if (ClearOut("space2")) { return true; }
            if (DivingGear.WornDivingGear(character, out float air) != null && air < TankLow + 10f && Escort.SpareTank(character, SpareGood) == null)
            {
                // Out there it would turn around at once, and again, and again.
                Finish($"氧氣只剩 {air:0}%，船上沒有滿的氧氣瓶");
                return true;
            }
            ready = true;
            // Checked again after the next trip.
            skipped.Clear();
            skipped.Add("space");
            skipped.Add("space2");
            skipped.Add("bag");
            trips++;
            Haul.Log(character, $"準備好了（空位 {OutsideLoad.FreePlaces(character)} 格，{(cutter == null ? "徒手" : cutter.Name)}）→ 出去採礦（第 {trips} 趟，還有 {queue.Count(Escort.IsAttachedMineral)} 個）");
            return false;
        }

        /// <summary>Cutters that couldn't be fuelled after all: on to the next one.</summary>
        private readonly HashSet<Item> badCutters = new HashSet<Item>();

        /// <summary>
        /// A cutter, what it runs on and some to spare. From a cabinet, else lent by a crewmate, else asked for from a
        /// player. True: still at it (or given up). Without any: just the plants.
        /// </summary>
        private bool PrepareCutter(double now, out Item cutter)
        {
            bool Usable(Item i) => !badCutters.Contains(i) && Cutters.Score(character, i) > 0f;
            cutter = character.Inventory.FindAllItems(Usable, recursive: true).OrderByDescending(i => Cutters.Score(character, i)).FirstOrDefault();
            if (cutter == null)
            {
                if (skipped.Add("cutter") && Item.ItemList.Any(i => Cutters.IsSource(character, i) && Usable(i)))
                {
                    return Start("切割器", new AIObjectiveGetItem(character, Cutters.Tag, objectiveManager, equip: false)
                    {
                        AllowStealing = false,
                        SpeakIfFails = false,
                        ItemFilter = i => Usable(i) && (i.GetRootInventoryOwner() == character || Cutters.IsSource(character, i)),
                        GetItemPriority = i => Cutters.Score(character, i)
                    });
                }
                if (Lending.Request(character, "cutter", "切割器", Usable, now) != Lending.Reply.None) { return true; }
                string who = Lending.Holders(character, Cutters.Is);
                NoCutter(who == null ? "船上沒有能用的切割器" : $"切割器在 {who} 身上，沒借到");
                return finished;
            }
            var tool = cutter;
            if (!Cutters.Ready(tool))
            {
                if (Cutters.Reload(character, tool, keepOne: false) is string done)
                {
                    Haul.Log(character, done);
                    return true;
                }
                if (skipped.Add($"fuel{tool.ID}"))
                {
                    return Start($"{tool.Name} 的{Cutters.FuelName(tool)}", Fuel(tool, 20f));
                }
                Haul.Log(character, $"{Cutters.NotReady(tool)} → 換別的切割器", Color.Orange);
                badCutters.Add(tool);
                skipped.Remove("cutter");
                nextReadyCheck = 0;
                return true;
            }
            float seconds = queue.Where(i => Escort.IsAttachedMineral(i) && !Gathering.ByHand(i)).Sum(i => i.GetComponent<LevelResource>().DeattachDuration);
            int spares = Cutters.Spares(tool, seconds);
            int have = Cutters.CarriedFuel(character, tool).Count();
            if (have < spares && skipped.Add($"spare{have}"))
            {
                return Start($"{tool.Name} 備用的{Cutters.FuelName(tool)}", Fuel(tool, 60f));
            }
            return false;
        }

        /// <summary>One more of what the cutter runs on (it's put in once it's here).</summary>
        private AIObjectiveGetItem Fuel(Item tool, float min) =>
            new AIObjectiveGetItem(character, Cutters.FuelIds(tool).ToArray(), objectiveManager, equip: false, checkInventory: false)
            {
                ItemCount = 1,
                AllowStealing = false,
                SpeakIfFails = false,
                // Carried ones count as fetched through the same filter: only those there were none of before.
                ItemFilter = i => i.GetRootInventoryOwner() == character ? Cutters.CarriedFuel(character, tool).Contains(i) : Cutters.IsFuelSource(character, tool, i, min)
            };

        private void NoCutter(string why)
        {
            if (!queue.Any(i => Gathering.ByHand(i) || Haul.Loose(i)))
            {
                Finish(why);
                return;
            }
            plantsOnly = true;
            queue.RemoveAll(i => Escort.IsAttachedMineral(i) && !Gathering.ByHand(i));
            Haul.Log(character, $"{why} → 只採植物", Color.Orange);
            Speech.Say(character, Talk.Report, Topic.Escort, $"{why}，我先採不用工具的植物。", $"cwpplants{character.ID}", 60f);
        }

        /// <summary>Puts what it doesn't need out there into the cabinets, one by one, until there's room (once per step).</summary>
        private bool ClearOut(string step)
        {
            clutter.RemoveAll(i => i.Removed || i.GetRootInventoryOwner() != character);
            int missing = Mining.Settings.FreeSlots - OutsideLoad.FreePlaces(character);
            if (clutter.Count == 0 && missing > 0 && skipped.Add(step))
            {
                clutter.AddRange(OutsideLoad.NotNeeded(character, carried.Contains, null).Take(missing));
                foreach (var item in clutter) { leftBehind.Add(item); }
                if (clutter.Count > 0) { Haul.Log(character, $"出去前留空位（現在 {OutsideLoad.FreePlaces(character)} 格，要 {Mining.Settings.FreeSlots} 格）：先把 {string.Join("、", clutter.Select(i => i.Name).Distinct())} 收回櫃子，採完再補上"); }
            }
            if (clutter.Count == 0) { return false; }
            var next = clutter[0];
            clutter.RemoveAt(0);
            return Start("收東西", new AIObjectiveCleanupItem(next, character, objectiveManager) { PreferredContainer = Storage.ContainerFor(character, next)?.GetComponent<ItemContainer>() });
        }

        /// <summary>For gear only (see <see cref="Fuel"/>).</summary>
        private AIObjectiveContainItem Tank(ItemContainer into, float condition, Func<Item, bool> removeOld)
        {
            var fill = new AIObjectiveContainItem(character, Tags.OxygenSource, into, objectiveManager)
            {
                ItemCount = 1,
                ConditionLevel = condition,
                RemoveExistingWhenNecessary = true,
                RemoveExistingPredicate = removeOld,
                AllowToFindDivingGear = false
            };
            if (into.HasSubContainers) { fill.TargetSlot = into.FindSuitableSubContainerIndex(Tags.OxygenSource); }
            return fill;
        }

        private bool Start(string what, AIObjective objective)
        {
            preparing = what;
            prepare = objective;
            bool Done()
            {
                RemoveSubObjective(ref prepare);
                nextReadyCheck = 0;
                return true;
            }
            AIObjective none = null;
            if (!TryAddSubObjective(ref none, () => objective, onCompleted: () => Done(), onAbandon: () =>
                {
                    Haul.Log(character, $"沒弄到{preparing}", Color.Orange);
                    Done();
                }))
            {
                prepare = null;
            }
            return true;
        }

        // ---------------------------------------------------------------- out there: cutting

        private const float CutCountRange = 500f;
        private readonly HashSet<Item> attached = new HashSet<Item>();

        /// <summary>
        /// Cut loose next to the bot: counted here, not when the cut reports. Once it's loose it's picked up and the cut
        /// dropped before that, and the beam cuts those next to each other at the same time.
        /// </summary>
        private void CountCut()
        {
            attached.RemoveWhere(i =>
            {
                if (Escort.IsAttachedMineral(i)) { return false; }
                if (!i.Removed && Vector2.DistanceSquared(i.WorldPosition, character.WorldPosition) < CutCountRange * CutCountRange)
                {
                    mined++;
                    threatWaits = 0;
                }
                return true;
            });
            if (character.CurrentHull == null) { attached.UnionWith(queue.Where(Escort.IsAttachedMineral)); }
            if (cutTarget == null || Escort.IsAttachedMineral(cutTarget)) { return; }
            cutTarget = null;
            RemoveSubObjective(ref cut);
        }

        /// <summary>Loose, or a mineral still stuck to the rock.</summary>
        private static bool Fetchable(Item item) => Haul.Loose(item) || Escort.IsAttachedMineral(item);

        /// <summary>Over to the mineral, then the cutter on it; cut loose, it's fetched like any other item.</summary>
        private void Cut(Item item)
        {
            if (Mining.TooDeep(character, item))
            {
                failed[item] = Timing.TotalTime + ItemCooldown * 5;
                Haul.Log(character, $"{item.Name} 太深，潛水裝受不了 → 跳過", Color.Orange);
                return;
            }
            RepairTool tool = null;
            if (!Gathering.ByHand(item))
            {
                var cutter = Cutters.Carried(character, ready: true);
                if (cutter == null && Cutters.Carried(character, ready: false) is Item empty)
                {
                    if (Cutters.Reload(character, empty, keepOne: true) is string done)
                    {
                        cutter = empty;
                        Haul.Log(character, done);
                    }
                    else
                    {
                        HeadHome($"{empty.Name} 的{Cutters.FuelName(empty)}用完了", Timing.TotalTime, danger: false);
                        return;
                    }
                }
                if (cutter == null)
                {
                    HeadHome("身上沒有切割器", Timing.TotalTime, danger: false);
                    return;
                }
                tool = cutter.GetComponent<RepairTool>();
            }
            bool near = Vector2.DistanceSquared(character.WorldPosition, item.WorldPosition) < CutRange * CutRange && character.CanSeeTarget(item);
            if (!near && cut == null)
            {
                ClearJobs(fetch);
                if (fetch != null && fetchTarget != item) { RemoveSubObjective(ref fetch); }
                fetchTarget = item;
                var target = item;
                TryAddSubObjective(ref fetch,
                    () => new AIObjectiveEscortReach(character, objectiveManager, target,
                        () => Vector2.DistanceSquared(character.WorldPosition, target.WorldPosition) < CutRange * CutRange * 0.8f && character.CanSeeTarget(target),
                        () => true, TravelTimeout, 150f) { PathOutside = character.CanSeeTarget(target) == otherSteering },
                    onCompleted: () => RemoveSubObjective(ref fetch),
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref fetch);
                        failed[target] = Timing.TotalTime + ItemCooldown;
                        Haul.Log(character, $"到不了 {target.Name} → 採別的", Color.Orange);
                    });
                return;
            }
            ClearJobs(cut);
            if (cut != null && cutTarget != item) { RemoveSubObjective(ref cut); }
            cutTarget = item;
            var mineral = item;
            TryAddSubObjective(ref cut,
                () => AIObjectiveGather.Create(character, objectiveManager, mineral, tool),
                onCompleted: () => RemoveSubObjective(ref cut),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref cut);
                    failed[mineral] = Timing.TotalTime + ItemCooldown;
                });
        }
    }
}
