using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 陪同出艙 (order "cwpescort"): the player picks a bot and a role (by job, guard, medic, helper). Vanilla only has
    /// "follow": followers trail the player around the sub, don't fight what attacks the player (outside they only back
    /// away from what attacks them), never treat anyone in the water, don't fetch what they'd need out there and don't
    /// help carry. An escort instead:
    /// - gets ready right away (spare oxygen tank; the guard a gun and ammo, the medic medicine, the helper a loaded
    ///   plasma cutter; a scooter when the player carries one), then keeps working aboard;
    /// - goes along once the player suits up, enters the airlock or leaves the sub (wrecks, ruins, the open sea);
    /// - guard: takes on hostiles near the player or attacking the team (big monsters only when they attack), within a leash;
    /// - medic: treats the player (and crewmates out with them) in the water, revives the downed in place;
    /// - helper: picks up what the player drops and minerals cut loose, mines nearby minerals, hauls it all home;
    /// - everyone: swaps its own tank from the spare, gives the player a fresh tank, drags the downed player home
    ///   when nobody can treat them; follows while fighting back instead of fleeing into the sub;
    /// - back aboard: stows what it brought, restocks, and goes back to work.
    /// </summary>
    internal static partial class Escort
    {
        internal static Module Register() => new Module("陪同出艙")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Escort", Settings.Load) },
            Patches = p =>
            {
                // The custom order's objective, fighting back while keeping up, what the player drops for the helper.
                p.Patch(typeof(AIObjectiveManager), nameof(AIObjectiveManager.CreateObjective), typeof(Escort), prefix: nameof(CreateObjectivePrefix),
                    args: new[] { typeof(Order), typeof(float), typeof(bool) });
                p.Patch(typeof(AIObjectiveCombat), "Move", typeof(Escort), prefix: nameof(CombatMovePrefix), args: new[] { typeof(float) });
                p.Patch(typeof(Item), nameof(Item.Drop), typeof(Escort), prefix: nameof(DropPrefix), postfix: nameof(DropPostfix),
                    args: new[] { typeof(Character), typeof(bool), typeof(bool), typeof(bool) });
                // An escort waiting aboard isn't "busy with an order" for vanilla either (unsafe rooms, helping crewmates).
                p.Patch(typeof(AIObjectiveManager), nameof(AIObjectiveManager.HasOrders), typeof(Escort), postfix: nameof(HasOrdersPostfix), args: Type.EmptyTypes);
                // Dismissed out there: home at once, not standing in the wreck until its air runs out. 2.22.2 M4: the one SetOrder
                // patch ("OrderHook", Escort.Patches.cs): this check, then Minds' in-character answer, then OrderChanged.
                p.Patch(typeof(AIObjectiveManager), nameof(AIObjectiveManager.SetOrder), typeof(Escort), prefix: nameof(SetOrderPrefix), postfix: nameof(SetOrderPostfix),
                    args: new[] { typeof(Order), typeof(bool) });
            }
        };

        internal static readonly Identifier OrderId = "cwpescort".ToIdentifier();
        private static readonly Identifier GuardOption = "guard".ToIdentifier();
        private static readonly Identifier MedicOption = "medic".ToIdentifier();
        private static readonly Identifier AssistOption = "assist".ToIdentifier();
        private static readonly Identifier MedicJob = "medicaldoctor".ToIdentifier();
        private static readonly Identifier SecurityJob = "securityofficer".ToIdentifier();
        private static readonly Identifier CaptainJob = "captain".ToIdentifier();

        private const double UpdateInterval = 0.5;
        private const double DropMemory = 180.0;
        private const double ResourceScanInterval = 10.0;
        /// <summary>A loose mineral is left alone this long: the player may be picking it up.</summary>
        internal const double LooseDelay = 2.0;
        /// <summary>A treatment the medic gave up on counts this long (someone drags instead).</summary>
        private const double GaveUpMemory = 30.0;

        private static readonly Dictionary<Item, (Character Charge, double Time)> dropped = new Dictionary<Item, (Character, double)>();
        private static readonly Dictionary<Item, double> looseSince = new Dictionary<Item, double>();
        private static readonly Dictionary<Item, Character> claims = new Dictionary<Item, Character>();
        private static readonly Dictionary<Character, double> downedSince = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> treatGaveUp = new Dictionary<Character, double>();
        private static readonly List<Item> resources = new List<Item>();
        private static double nextUpdate;
        private static double nextResourceScan;
        private static bool anyOut;

        public static void Reset()
        {
            dropped.Clear();
            looseSince.Clear();
            claims.Clear();
            downedSince.Clear();
            treatGaveUp.Clear();
            treatedAt.Clear();
            resources.Clear();
            ResetReinforce();
            // 2.22.2 (§20): the boarding and extraction publishers, and their board kinds, which run on this module's escort
            // objective (defined here, before any solve of the round: BoardKinds.Connect is the integrator's; Executor.Define
            // is keyed by kind, so defining them again each round changes nothing).
            Boarding.Reset();
            Extract.Reset();
            Executor.Define(Boarding.Spec());
            Executor.Define(Extract.Spec());
            nextUpdate = 0.0;
            nextResourceScan = 0.0;
            anyOut = false;
        }

        internal static string RoleName(EscortRole role) => role switch
        {
            EscortRole.Guard => "護衛",
            EscortRole.Medic => "救護",
            _ => "助手"
        };

        /// <summary>The chosen option, or by job: medics treat, security and captains guard, everyone else helps.</summary>
        internal static EscortRole RoleFor(Character bot, Identifier option)
        {
            if (option == GuardOption) { return EscortRole.Guard; }
            if (option == MedicOption) { return EscortRole.Medic; }
            if (option == AssistOption) { return EscortRole.Assist; }
            var job = bot?.Info?.Job?.Prefab?.Identifier ?? Identifier.Empty;
            if (job == MedicJob || bot?.IsMedic == true) { return EscortRole.Medic; }
            if (job == SecurityJob || job == CaptainJob || bot?.IsSecurity == true) { return EscortRole.Guard; }
            return EscortRole.Assist;
        }

        private static readonly Dictionary<Character, double> treatedAt = new Dictionary<Character, double>();
        private const double TreatMemory = 20.0;

        /// <summary>Called for every bot from <see cref="Heartbeat.SortObjectivesPrefix"/>; runs twice a second.</summary>
        public static void Update()
        {
            if (!Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;

            var charges = new HashSet<Character>();
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.Removed || c.IsDead) { continue; }
                var escort = Of(c);
                if (escort != null && escort.IsOut && escort.Charge != null) { charges.Add(escort.Charge); }
            }
            anyOut = charges.Count > 0;

            foreach (var item in dropped.Where(p => p.Key.Removed || p.Key.ParentInventory != null || now - p.Value.Time > DropMemory).Select(p => p.Key).ToList())
            {
                dropped.Remove(item);
            }
            foreach (var item in claims.Where(p => p.Key.Removed || p.Value.Removed || p.Value.IsDead || p.Key.ParentInventory != null || Of(p.Value)?.InField != true).Select(p => p.Key).ToList())
            {
                claims.Remove(item);
            }
            var watched = new HashSet<Character>(charges);
            foreach (var charge in charges) { watched.UnionWith(MatesOf(charge)); }
            foreach (var c in downedSince.Keys.Where(c => c.Removed || c.IsDead || !c.IsIncapacitated || !watched.Contains(c)).ToList())
            {
                downedSince.Remove(c);
            }
            foreach (var c in watched)
            {
                if (c.IsIncapacitated && !downedSince.ContainsKey(c)) { downedSince[c] = now; }
            }
            foreach (var charge in treatGaveUp.Keys.Where(c => now - treatGaveUp[c] > GaveUpMemory).ToList()) { treatGaveUp.Remove(charge); }
            UpdateReinforce(now);

            if (!anyOut)
            {
                looseSince.Clear();
                return;
            }
            if (now >= nextResourceScan)
            {
                nextResourceScan = now + ResourceScanInterval;
                resources.Clear();
                resources.AddRange(Item.ItemList.Where(i => !i.Removed && i.GetComponent<LevelResource>() != null));
            }
            foreach (var item in resources)
            {
                if (IsLoose(item)) { if (!looseSince.ContainsKey(item)) { looseSince[item] = now; } }
                else { looseSince.Remove(item); }
            }
            foreach (var item in looseSince.Keys.Where(i => i.Removed).ToList()) { looseSince.Remove(item); }
        }

        // ---------------------------------------------------------------- shared actions

        private static readonly Identifier MobileContainer = "mobilecontainer".ToIdentifier();

        /// <summary>A tank good enough to hand over or swap in, carried loose or in a bag (not in gear or a tool).</summary>
        internal static Item SpareTank(Character c, float min) =>
            c?.Inventory?.FindItem(i => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= min &&
                (i.Container == null || i.Container.HasTag(MobileContainer)), recursive: true);

        /// <summary>
        /// Puts <paramref name="tank"/> into the gear <paramref name="wearer"/> breathes from; the old tanks go into
        /// <paramref name="helper"/>'s inventory (dropped only if there is no room). Null if it didn't work.
        /// </summary>
        internal static string SwapTank(Character helper, Character wearer, Item tank)
        {
            var gear = DivingGear.WornDivingGear(wearer, out _);
            var container = gear?.GetComponent<ItemContainer>();
            if (container == null || tank == null || tank.Removed) { return null; }
            var old = container.Inventory.AllItems.Where(i => i.HasTag(Tags.OxygenSource)).ToList();
            foreach (var t in old)
            {
                if (!(helper.Inventory?.TryPutItem(t, helper, new[] { InvSlotType.Any }) ?? false)) { t.Drop(helper); }
            }
            if (container.Inventory.TryPutItem(tank, helper)) { return $"{gear.Name} 換上新的氧氣瓶（{tank.ConditionPercentage:0}%）"; }
            foreach (var t in old) { container.Inventory.TryPutItem(t, helper); }
            return null;
        }

        /// <summary>"只剩 12%", or empty / no tank at all.</summary>
        internal static string TankText(float level) => level <= 0.5f ? "空了（或沒裝氧氣瓶）" : $"只剩 {level:0}%";

        internal static void Log(Character bot, string text, Color? color = null) =>
            CrewWorkPriorities.Log.Line($"[CWP 陪同] {bot.Name}：{text}", color ?? Color.LightGreen);
    }
}
