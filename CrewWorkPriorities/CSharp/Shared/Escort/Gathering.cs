using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What sticks to the rock out there, and how it comes off.
    /// Minerals require cutting equipment in the hands: cut loose, then picked up. Plants require nothing, and vanilla's
    /// tools only work on what requires one: a cutter burns on them forever, they are picked by hand (a second or so).
    /// Some only look like minerals (monsters in disguise, targets for a drill station): they never come off.
    /// </summary>
    internal static class Gathering
    {
        internal enum Way { None, Hand, Tool }

        /// <summary>Takes longer than this: not meant to come off at all ("infinity", 999).</summary>
        private const float MaxTime = 60f;
        private static readonly Dictionary<ItemPrefab, Way> ways = new Dictionary<ItemPrefab, Way>();

        public static void Reset()
        {
            ways.Clear();
            Cutters.Reset();
        }

        /// <summary>The same for every item of a kind: read once.</summary>
        internal static Way WayOf(Item item)
        {
            if (item?.GetComponent<LevelResource>() is not LevelResource resource) { return Way.None; }
            if (ways.TryGetValue(item.Prefab, out var known)) { return known; }
            var way = Way.None;
            if (!resource.RequiredItems.Any())
            {
                if (item.GetComponent<Holdable>() is Holdable holdable && holdable.PickingTime <= MaxTime) { way = Way.Hand; }
            }
            else if (resource.DeattachDuration <= MaxTime && resource.RequiredItems.TryGetValue(RelatedItem.RelationType.Equipped, out var tools) &&
                tools.Any(t => t.Identifiers.Any(id => id == Cutters.Tag || ItemPrefab.Prefabs.Any(p => p.Identifier == id && p.Tags.Contains(Cutters.Tag)))))
            {
                way = Way.Tool;
            }
            return ways[item.Prefab] = way;
        }

        internal static bool ByHand(Item item) => WayOf(item) == Way.Hand;
    }

    /// <summary>
    /// Cutting tools, the modded ones included: what a tool runs on is read from the tool itself (a plasma cutter takes
    /// oxygen, an ion cutter or a mining drill batteries), never assumed.
    /// </summary>
    internal static class Cutters
    {
        internal static readonly Identifier Tag = "cuttingequipment".ToIdentifier();
        private static readonly Identifier Weapon = "weapon".ToIdentifier();
        private static readonly Identifier MobileContainer = "mobilecontainer".ToIdentifier();
        private static readonly Identifier Battery = "mobilebattery".ToIdentifier();
        /// <summary>Welding fuel in a cutter explodes.</summary>
        private static readonly Identifier WeldingFuel = "weldingtoolfuel".ToIdentifier();
        private static readonly Identifier[] Explosive = new[] { "weldingtoolfuel", "weldingfueltank", "incendiumfueltank" }.Select(s => s.ToIdentifier()).ToArray();
        /// <summary>A drill barely scratches a hull.</summary>
        private const float HullCutting = -0.3f;
        private const float FuelLeft = 10f;
        private const int MaxSpares = 3;
        private const double AboardTime = 5.0;

        private static readonly Dictionary<ItemPrefab, float> drains = new Dictionary<ItemPrefab, float>();
        private static readonly Dictionary<ItemPrefab, (bool Found, double Until)> aboard = new Dictionary<ItemPrefab, (bool, double)>();

        internal static void Reset()
        {
            drains.Clear();
            aboard.Clear();
        }

        /// <summary>
        /// Gets minerals off the rock and fits into a slot. Not weapons that count as cutting equipment (flamers), nor
        /// rigs worn on the back and held in both hands (they'd take the place of the bag).
        /// </summary>
        internal static bool Is(Item item) =>
            item != null && !item.Removed && item.Condition > 0f && item.HasTag(Tag) && !item.HasTag(Weapon) && item.AllowedSlots.Contains(InvSlotType.Any) &&
            item.GetComponent<RepairTool>() is RepairTool tool && tool.StructureFixAmount < 0f && tool.HitItems && tool.DeattachSpeed > 0f;

        internal static bool CutsHull(Item item) => Is(item) && item.GetComponent<RepairTool>().StructureFixAmount <= HullCutting;

        private static List<RelatedItem> Needs(Item tool) =>
            tool.GetComponent<RepairTool>() is RepairTool t && t.RequiredItems.TryGetValue(RelatedItem.RelationType.Contained, out var list) && list.Count > 0 ? list : null;

        private static bool Explodes(Item item) => Explosive.Any(item.HasTag);

        /// <summary>Something the tool runs on, with something left in it.</summary>
        internal static bool IsFuel(Item tool, Item item) =>
            item != null && !item.Removed && item.Condition > 0f && !Explodes(item) && Needs(tool) is List<RelatedItem> needs && needs.Any(n => n.MatchesItem(item));

        /// <summary>Ready to cut (a tool that needs no fuel always is).</summary>
        internal static bool Ready(Item tool)
        {
            if (!Is(tool)) { return false; }
            var inside = tool.OwnInventory?.AllItems.ToList() ?? new List<Item>();
            return !inside.Any(Explodes) && (Needs(tool) == null || inside.Any(i => IsFuel(tool, i)));
        }

        /// <summary>The identifiers and tags of its fuel (for vanilla's objectives).</summary>
        internal static ImmutableHashSet<Identifier> FuelIds(Item tool) =>
            Needs(tool)?.SelectMany(n => n.Identifiers).Where(id => id != WeldingFuel && !Explosive.Contains(id)).ToImmutableHashSet() ?? ImmutableHashSet<Identifier>.Empty;

        internal static string FuelName(Item tool)
        {
            var ids = FuelIds(tool);
            if (ids.Contains(Tags.OxygenSource)) { return "氧氣瓶"; }
            if (ids.Contains(Battery)) { return "電池"; }
            return ItemPrefab.Prefabs.FirstOrDefault(p => ids.Contains(p.Identifier) || ids.Any(id => p.Tags.Contains(id)))?.Name.Value ?? "燃料";
        }

        /// <summary>Why it can't be used, in words.</summary>
        internal static string NotReady(Item tool) => $"{tool.Name} 沒有能用的{FuelName(tool)}";

        internal static float Speed(Item tool) =>
            tool.GetComponent<RepairTool>() is RepairTool t ? t.DeattachSpeed * (1f + tool.GetQualityModifier(Quality.StatType.RepairToolDeattachTimeMultiplier)) : 0f;

        /// <summary>Condition its fuel loses per second of cutting (0: unknown or none).</summary>
        private static float Drain(Item tool)
        {
            if (drains.TryGetValue(tool.Prefab, out float known)) { return known; }
            float drain = 0f;
            foreach (var e in tool.Prefab.ConfigElement?.Element.Descendants() ?? Enumerable.Empty<System.Xml.Linq.XElement>())
            {
                string Value(string name) => e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
                if (!e.Name.LocalName.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase) || e.Parent?.Name.LocalName.Equals("RepairTool", StringComparison.OrdinalIgnoreCase) != true ||
                    Value("type")?.Equals("OnUse", StringComparison.OrdinalIgnoreCase) != true || Value("setvalue") == "true" ||
                    (Value("target") ?? Value("targettype"))?.Contains("Contained", StringComparison.OrdinalIgnoreCase) != true) { continue; }
                if (float.TryParse(Value("condition"), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v < 0f) { drain = Math.Max(drain, -v); }
            }
            return drains[tool.Prefab] = drain;
        }

        /// <summary>How many full ones to take along besides the one inside, to cut <paramref name="seconds"/> worth of minerals.</summary>
        internal static int Spares(Item tool, float seconds)
        {
            float drain = Drain(tool);
            if (drain <= 0f || Needs(tool) == null) { return 0; }
            // Half as much again for aiming.
            float each = 100f / drain;
            return Math.Clamp((int)Math.Ceiling(seconds * 1.5f / Math.Max(Speed(tool), 0.1f) / each) - 1, 0, MaxSpares);
        }

        /// <summary>Carried loose or in a bag, not in gear or another tool.</summary>
        internal static IEnumerable<Item> CarriedFuel(Character bot, Item tool) =>
            bot.Inventory?.FindAllItems(i => IsFuel(tool, i) && i.ConditionPercentage >= FuelLeft && (i.Container == null || i.Container.HasTag(MobileContainer)), recursive: true)
                ?? Enumerable.Empty<Item>();

        /// <summary>
        /// Fuel aboard to fetch for it, on a shelf or the floor: never out of gear, another tool or someone's inventory.
        /// (Vanilla's "contain item" takes any tank the bot has, the one in the suit it wears included.)
        /// </summary>
        internal static bool IsFuelSource(Character bot, Item tool, Item item, float min) =>
            IsFuel(tool, item) && item.ConditionPercentage >= min && item.GetRootInventoryOwner() is not Character && TaskSpawner.IsRestockSource(item, bot) &&
            !Precious.IsPrecious(item) && (item.Container == null || item.Container.GetComponent<Pickable>() == null);

        /// <summary>
        /// Swaps in a spare it carries (loose or in a bag). Out there the last spare oxygen tank stays for breathing
        /// (<paramref name="keepOne"/>; aboard there's another one to be had). Null: there is none.
        /// </summary>
        internal static string Reload(Character bot, Item tool, bool keepOne = true)
        {
            if (!Is(tool) || tool.GetComponent<ItemContainer>()?.Inventory is not ItemInventory inventory) { return null; }
            var spares = CarriedFuel(bot, tool).OrderByDescending(i => i.ConditionPercentage).ToList();
            if (keepOne && bot.NeedsAir && spares.Count == 1 && spares[0].HasTag(Tags.OxygenSource)) { return null; }
            if (spares.Count == 0) { return null; }
            // The fullest tank is for breathing, too.
            var fresh = keepOne && bot.NeedsAir && spares[0].HasTag(Tags.OxygenSource) ? spares[^1] : spares[0];
            foreach (var old in inventory.AllItems.ToList())
            {
                if (!bot.Inventory.TryPutItem(old, bot, new[] { InvSlotType.Any }) && !Pockets.TryPack(bot, old)) { return null; }
            }
            return inventory.TryPutItem(fresh, bot) ? $"{tool.Name} 換上{FuelName(tool)}（{fresh.ConditionPercentage:0}%）" : null;
        }

        /// <summary>Fuel for it lies aboard where the bot can take it, or the bot carries some.</summary>
        internal static bool FuelAboard(Character bot, Item tool)
        {
            if (Needs(tool) == null || CarriedFuel(bot, tool).Any()) { return true; }
            double now = Timing.TotalTime;
            if (aboard.TryGetValue(tool.Prefab, out var cached) && now < cached.Until) { return cached.Found; }
            bool found = Item.ItemList.Any(i => IsFuelSource(bot, tool, i, FuelLeft * 2f));
            aboard[tool.Prefab] = (found, now + AboardTime);
            return found;
        }

        /// <summary>How good a choice it is: ready, or with fuel to be had, then how fast it cuts. 0: no use.</summary>
        internal static float Score(Character bot, Item tool) =>
            !Is(tool) ? 0f : Ready(tool) ? 2f * Speed(tool) : FuelAboard(bot, tool) ? Speed(tool) : 0f;

        /// <summary>The best one it carries; with <paramref name="ready"/> only one that cuts right now.</summary>
        internal static Item Carried(Character bot, bool ready) =>
            bot?.Inventory?.FindAllItems(i => ready ? Ready(i) : Is(i), recursive: true).OrderByDescending(i => Score(bot, i)).FirstOrDefault();

        /// <summary>One aboard it may take, worth taking.</summary>
        internal static bool IsSource(Character bot, Item item) =>
            Is(item) && TaskSpawner.IsRestockSource(item, bot) && item.GetRootInventoryOwner() is not Character && !Precious.IsPrecious(item) && Score(bot, item) > 0f;
    }

    /// <summary>Getting one thing off the rock: cut (<see cref="AIObjectiveEscortMine"/>) or picked by hand.</summary>
    internal abstract class AIObjectiveGather : AIObjective
    {
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;
        public override bool KeepDivingGearOn => true;

        public readonly Item Mineral;
        protected readonly LevelResource resource;
        protected bool finished;
        /// <summary>It came off by this bot's work (the player may have been quicker).</summary>
        public bool Ours { get; protected set; }

        protected AIObjectiveGather(Character character, AIObjectiveManager objectiveManager, Item mineral)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Mineral = mineral;
            resource = mineral?.GetComponent<LevelResource>();
        }

        internal static AIObjectiveGather Create(Character character, AIObjectiveManager manager, Item mineral, RepairTool tool) =>
            Gathering.ByHand(mineral) ? new AIObjectiveHandPick(character, manager, mineral) : new AIObjectiveEscortMine(character, manager, mineral, tool);

        public override float GetPriority()
        {
            Priority = finished ? 0f : AIObjectiveManager.LowestOrderPriority;
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        /// <summary>No longer on the rock: done here, whoever got it off.</summary>
        protected bool Off()
        {
            if (Mineral != null && !Mineral.Removed && resource != null && resource.Attached) { return false; }
            if (Mineral == null || Mineral.Removed) { Finish(false, "不見了"); }
            else if (Mineral.GetRootInventoryOwner() is Character other && other != character) { Finish(false, $"{other.Name} 先採走了"); }
            else
            {
                Ours |= Mineral.GetRootInventoryOwner() == character;
                Finish(true, null);
            }
            return true;
        }

        protected void Finish(bool success, string reason)
        {
            if (finished) { return; }
            finished = true;
            if (success) { IsCompleted = true; }
            else
            {
                Abandon = true;
                Escort.Log(character, $"沒採到 {Mineral?.Name}：{reason}", Color.Orange);
            }
        }
    }

    /// <summary>
    /// A plant: up to it, then vanilla's own timed pick (it breaks off when the aim key is held or the bot drifts out of
    /// reach). It ends up in a slot or the bag.
    /// </summary>
    internal sealed class AIObjectiveHandPick : AIObjectiveGather
    {
        private const float TimeLimit = 60f;
        private const float CloseUp = 250f;
        private const float ReachTime = 10f;
        private const float RetryTime = 1f;
        private const int MaxTries = 4;

        public override Identifier Identifier { get; set; } = "cwp hand pick".ToIdentifier();

        private AIObjectiveGoTo goTo;
        private float elapsed, outOfReach, retry;
        private int tries;

        public AIObjectiveHandPick(Character character, AIObjectiveManager objectiveManager, Item mineral)
            : base(character, objectiveManager, mineral) { }

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            if (Off())
            {
                Pack();
                return;
            }
            if ((elapsed += deltaTime) > TimeLimit)
            {
                Finish(false, "超時");
                return;
            }
            Vector2 to = Mineral.WorldPosition - character.WorldPosition;
            if (character.PickingItem == Mineral)
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                return;
            }
            if (to.LengthSquared() > CloseUp * CloseUp)
            {
                bool open = character.CurrentHull == null;
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(Mineral, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: CloseUp * 0.6f)
                    {
                        AllowGoingOutside = true,
                        SpeakIfFails = false,
                        DebugLogWhenFails = false,
                        UsePathingOutside = !open
                    },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Finish(false, "游不過去"));
                return;
            }
            RemoveSubObjective(ref goTo);
            if (!character.CanInteractWith(Mineral))
            {
                if ((outOfReach += deltaTime) > ReachTime)
                {
                    Finish(false, $"伸手碰不到（離 {to.Length() / 100f:0.0} 公尺）");
                    return;
                }
                if (to.LengthSquared() > 1f) { SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(to)); }
                return;
            }
            SteeringManager.Reset();
            if ((retry -= deltaTime) > 0f) { return; }
            if (++tries > MaxTries)
            {
                Finish(false, $"徒手採了 {MaxTries} 次都沒採下來");
                return;
            }
            retry = RetryTime;
            Mineral.TryInteract(character, ignoreRequiredItems: false, forceSelectKey: true);
        }

        /// <summary>Out of the hands again (vanilla puts it there when it thinks it should be equipped).</summary>
        private void Pack()
        {
            if (IsCompleted && character.HeldItems.Contains(Mineral) && !character.TryPutItemInAnySlot(Mineral)) { Pockets.TryPack(character, Mineral); }
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
