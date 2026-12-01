using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    internal enum EscortRole { Guard, Medic, Assist }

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
    internal static class Escort
    {
        /// <summary>&lt;Escort&gt;: the escort order (陪同出艙), bots going out with the player as guard, medic or helper.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Also follow the player into a friendly outpost (off: they wait aboard there).</summary>
            public static bool Outposts;
            /// <summary>Guards take on hostiles this close to the player (or attacking the team).</summary>
            public static float GuardRange = 1200f;
            /// <summary>Farther than this from the player, escorts drop what they're doing (a chase, a pickup) and catch up.</summary>
            public static float Leash = 2500f;
            /// <summary>Monsters with at least this much health are only fought when they attack (0 = fight anything).</summary>
            public static float BigHealth = 1000f;
            /// <summary>Helpers pick up what the player drops and minerals cut loose; mine with a plasma cutter.</summary>
            public static bool Collect = true;
            public static bool Mine = true;
            public static float CollectRange = 1500f;
            /// <summary>Medics treat the player below this vitality (and crewmates out with them below 60).</summary>
            public static float Care = 90f;
            /// <summary>Spare magazines/stacks a guard takes along.</summary>
            public static int Ammo = 2;
            /// <summary>Waiting aboard: restocking the kit and stowing what was brought back, at this priority.</summary>
            public static float ChorePriority = 40f;
            /// <summary>Take a scooter along when the player carries one.</summary>
            public static bool Scooter = true;
            /// <summary>Free places (backpack and bag slots) a helper sets out with; what it doesn't need stays aboard (0 = off).</summary>
            public static int FreeSlots = 6;
            /// <summary>Out of the player's line of fire while they cut, weld or shoot.</summary>
            public static bool KeepClear = true;
            /// <summary>Guards fight from places abreast of the charge, escorts don't float into each other.</summary>
            public static bool Formation = true;
            /// <summary>What each role takes along besides air (a spare tank), the guard's gun and the helper's cutter.</summary>
            public static List<(EscortRole[] Roles, CarryEntry Entry)> Kit = DefaultKit();

            private static readonly EscortRole[] AllRoles = { EscortRole.Guard, EscortRole.Medic, EscortRole.Assist };

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Outposts = r.Bool("outposts", false);
                GuardRange = r.Float("guardrange", 1200f, 200f, 5000f);
                Leash = r.Float("leash", 2500f, 500f, 10000f);
                BigHealth = r.Float("bighealth", 1000f, 0f, 100000f);
                Collect = r.Bool("collect", true);
                Mine = r.Bool("mine", true);
                CollectRange = r.Float("collectrange", 1500f, 200f, 5000f);
                Care = r.Float("care", 90f, 10f, 100f);
                Ammo = r.Int("ammo", 2, 0, 10);
                ChorePriority = r.Priority("chorepriority", 40f);
                Scooter = r.Bool("scooter", true);
                FreeSlots = r.Int("freeslots", 6, 0, 30);
                KeepClear = r.Bool("keepclear", true);
                Formation = r.Bool("formation", true);
                var kit = new List<(EscortRole[], CarryEntry)>();
                foreach (var c in r.Children("carry"))
                {
                    var roles = new List<EscortRole>();
                    foreach (var id in Config.SplitIds(c.Attribute("role")?.Value ?? "all"))
                    {
                        if (id == "all") { roles.AddRange(AllRoles); }
                        else if (Enum.TryParse(id.Value, ignoreCase: true, out EscortRole role)) { roles.Add(role); }
                        else { r.Warn($"Escort：<Carry role=\"{id}\"> 無效（可用 guard, medic, assist, all）"); }
                    }
                    var entry = ProfileParser.ParseCarry(c, "Escort", r.Warnings);
                    if (entry != null && roles.Count > 0) { kit.Add((roles.Distinct().ToArray(), entry)); }
                }
                Kit = r.Children("carry").Any() ? kit : DefaultKit();
            }

            /// <summary>Medic: bandages, painkillers, blood; everyone else: a bandage, a burn treatment and a painkiller.</summary>
            private static List<(EscortRole[] Roles, CarryEntry Entry)> DefaultKit()
            {
                CarryEntry Entry(string items, int count, string treats = null) => new CarryEntry
                {
                    Items = Config.SplitIds(items).ToArray(),
                    Count = count,
                    Treats = Config.SplitIds(treats).ToArray()
                };
                return new List<(EscortRole[], CarryEntry)>
                {
                    (new[] { EscortRole.Medic }, Entry("antibleeding3,antibleeding2,antibleeding1", 4, "bleeding")),
                    (new[] { EscortRole.Medic }, Entry("antidama2,antidama1", 2)),
                    (new[] { EscortRole.Medic }, Entry("antibloodloss2,antibloodloss1", 2)),
                    // Out there whoever goes along patches the player up: bleeding, burns (plastiseal) and pain (bites, gunshots).
                    (new[] { EscortRole.Guard, EscortRole.Assist }, Entry("antibleeding2,antibleeding1", 2, "bleeding")),
                    // A burn treatment and a painkiller: these vanilla ones or anything treating as well (modded ones too).
                    (new[] { EscortRole.Guard, EscortRole.Assist }, Entry("antibleeding2", 1, "burn")),
                    (new[] { EscortRole.Guard, EscortRole.Assist }, Entry("antidama1", 1, "damage")),
                };
            }
        }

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

        // ---------------------------------------------------------------- registry

        /// <summary>The bot's escort order, if it has one.</summary>
        internal static AIObjectiveEscort Of(Character bot) =>
            bot?.AIController is HumanAIController ai ? Of(ai.ObjectiveManager) : null;

        internal static AIObjectiveEscort Of(AIObjectiveManager manager)
        {
            if (manager == null) { return null; }
            foreach (var order in manager.CurrentOrders)
            {
                if (order?.Objective is AIObjectiveEscort escort) { return escort; }
            }
            return null;
        }

        /// <summary>Out with its charge (or gathering at the airlock): not available for crew-wide jobs.</summary>
        internal static bool IsOut(Character bot) => Of(bot) is { IsOut: true };

        /// <summary>
        /// Orders that take the bot away from its normal work right now. An escort waiting aboard for its charge to go
        /// out keeps working like anyone else (battle stations, ammo runs, rescues).
        /// </summary>
        internal static bool HasActiveOrders(AIObjectiveManager manager)
        {
            if (manager == null) { return false; }
            if (manager.ForcedOrder != null) { return true; }
            foreach (var order in manager.CurrentOrders)
            {
                if (order?.Objective is AIObjectiveEscort escort && escort.OnStandby) { continue; }
                return true;
            }
            return false;
        }

        /// <summary>The escorts out with this charge (able to act).</summary>
        internal static List<AIObjectiveEscort> TeamOf(Character charge)
        {
            var team = new List<AIObjectiveEscort>();
            if (charge == null) { return team; }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || c.IsIncapacitated || !c.IsBot) { continue; }
                var escort = Of(c);
                if (escort != null && escort.Charge == charge && escort.IsOut) { team.Add(escort); }
            }
            return team;
        }

        /// <summary>Everyone of ours out there with the charge (not the charge): escorts, other players; the downed too.</summary>
        internal static List<Character> MatesOf(Character charge)
        {
            var mates = new List<Character>();
            if (charge == null) { return mates; }
            foreach (var c in Character.CharacterList)
            {
                if (c == charge || c.Removed || c.IsDead || !c.IsHuman || !c.IsOnPlayerTeam || !IsAway(c)) { continue; }
                if (Of(c)?.Charge == charge || Vector2.DistanceSquared(c.WorldPosition, charge.WorldPosition) < AIObjectiveEscort.TeamRange * AIObjectiveEscort.TeamRange) { mates.Add(c); }
            }
            return mates;
        }

        /// <summary>Whoever escorts are out with right now.</summary>
        internal static List<Character> Charges() =>
            Character.CharacterList.Where(c => c.IsBot && !c.Removed && !c.IsDead).Select(Of).Where(e => e != null && e.IsOut && e.Charge != null && !e.Charge.Removed && !e.Charge.IsDead)
                .Select(e => e.Charge).Distinct().ToList();

        /// <summary>
        /// An escort actually out there (in the water or in the other sub, not still aboard looking for a suit) is close
        /// enough to take care of the downed charge: no one needs to come from the sub.
        /// </summary>
        internal static bool Handles(Character patient) =>
            TeamOf(patient).Any(e => e.InField && !(e.character.CurrentHull != null && WorldState.IsCrewSub(e.character.Submarine)) &&
                Vector2.Distance(e.character.WorldPosition, patient.WorldPosition) < AIObjectiveEscort.TeamRange);

        /// <summary>Gear the escort keeps while it has the order (Tidy leaves it alone).</summary>
        internal static bool IsKit(Item item, Character bot) => item != null && Of(bot)?.IsKit(item) == true;

        /// <summary>Put away to make room for a trip outside: not restocked until that order is over.</summary>
        internal static bool LeftBehind(Character bot, CarryEntry entry) =>
            Of(bot)?.LeftBehind(entry) == true || Haul.Of(bot)?.LeftBehind(entry) == true;

        /// <summary>Picked up out there and not stowed yet (Tidy leaves it to the escort, even if the player handed it over).</summary>
        internal static bool IsHaul(Item item, Character bot) => item != null && Of(bot)?.IsHaul(item) == true;

        /// <summary>Out in the field, suited, breathing: find safety shouldn't pull it back into the sub (vanilla follow does the same).</summary>
        internal static bool KeepsOut(Character bot, AIObjectiveFindSafety findSafety)
        {
            var escort = Of(bot);
            bool escorting = escort != null && (escort.IsOut || (escort.Returning && !escort.Idle));
            // Hauling or mining on its own too: vanilla only lets go-to and return orders stay out there.
            if (!escorting && Haul.Of(bot)?.InField != true && SiteWork.Of(bot)?.Working != true) { return false; }
            var hull = bot.CurrentHull;
            // Gathering aboard: our own sub's dangers are handled as usual.
            if (hull != null && WorldState.IsCrewSub(bot.Submarine)) { return false; }
            // A hauler in a fire or gas: find safety gets it out (an escort has its own way out, EscortObjective.ActAvoid).
            if (!escorting && Hazards.Any && Hazards.At(bot) != null) { return false; }
            if (hull == null) { return HumanAIController.HasDivingSuit(bot) || (bot.IsImmuneToPressure && !bot.IsLowInOxygen); }
            if (bot.IsLowInOxygen && (bot.AnimController.HeadInWater ? !HumanAIController.HasDivingGear(bot) : HumanAIController.HasDivingSuit(bot, 0f, requireOxygenTank: false)))
            {
                return false;
            }
            return findSafety == null || !findSafety.NeedMoreDivingGear(hull, AIObjectiveFindDivingGear.GetMinOxygen(bot));
        }

        // ---------------------------------------------------------------- where the charge is

        /// <summary>In the water, or in a sub that isn't ours: a wreck, ruin, beacon, enemy or mission sub (a friendly outpost only with outposts="true").</summary>
        internal static bool IsAway(Character c)
        {
            if (c == null) { return false; }
            var hull = c.CurrentHull ?? c.AnimController?.CurrentHull;
            var sub = c.Submarine;
            if (hull == null || sub == null) { return true; }
            if (WorldState.IsCrewSub(sub)) { return false; }
            if (sub.Info?.IsOutpost == true && Level.IsLoadedFriendlyOutpost && !Settings.Outposts) { return false; }
            return true;
        }

        /// <summary>
        /// A way out of the sub, whatever the design: a room named an airlock (inner and outer door), one with a door or
        /// hatch to the sea (top hatch, side hatch, an undocked docking port), or a permanent opening with no door at all
        /// (a moonpool, an open shaft).
        /// </summary>
        internal static bool IsExit(Hull hull) => hull != null && (IsAirlockRoom(hull) || HasSeaDoor(hull) || HasSeaOpening(hull));

        /// <summary>
        /// The charge is on the way out: in an airlock, or suited up next to a door or opening to the sea. A hatch room
        /// that is just a corridor (top hatch, docking hatch) doesn't count when walked through in normal clothes.
        /// </summary>
        internal static bool IsDeparture(Hull hull, bool suited) => hull != null && (IsAirlockRoom(hull) || (suited && (HasSeaDoor(hull) || HasSeaOpening(hull))));

        // Hull.IsAirlock can't be trusted (vanilla sets it for every hull once any airlock-tagged item exists elsewhere).
        private static bool IsAirlockRoom(Hull hull) => hull.RoomName != null && hull.RoomName.Contains("airlock", StringComparison.OrdinalIgnoreCase);

        private static bool HasSeaDoor(Hull hull) => hull.ConnectedGaps.Any(g => !g.IsRoomToRoom && g.ConnectedDoor != null);

        /// <summary>A gap to the sea placed in the editor (not a hole in a wall), big enough to swim through and open.</summary>
        private static bool HasSeaOpening(Hull hull) =>
            hull.ConnectedGaps.Any(g => !g.IsRoomToRoom && g.ConnectedDoor == null && g.ConnectedWall == null && g.Open > 0.5f && g.Size >= 50f);

        /// <summary>What kind of way out a room is (for the log).</summary>
        internal static string ExitKind(Hull hull) =>
            hull == null ? "?" : IsAirlockRoom(hull) ? "氣閘" : HasSeaDoor(hull) ? "通海的門/艙口" : HasSeaOpening(hull) ? "通海的開口（月池）" : "不是出口";

        // ---------------------------------------------------------------- loot and minerals

        internal static bool IsLoose(Item item)
        {
            if (item == null || item.Removed || item.ParentInventory != null || item.GetComponent<Pickable>() == null) { return false; }
            var holdable = item.GetComponent<Holdable>();
            return holdable == null || !holdable.Attached;
        }

        internal static bool IsMineral(Item item) => item?.GetComponent<LevelResource>() != null;

        /// <summary>Still on the rock, and something a bot can get off it (cut loose or picked by hand).</summary>
        internal static bool IsAttachedMineral(Item item) =>
            item != null && !item.Removed && item.ParentInventory == null && item.GetComponent<LevelResource>() is LevelResource r && r.Attached &&
            Gathering.WayOf(item) != Gathering.Way.None;

        /// <summary>Loose items near the charge a helper may take: what the charge dropped, minerals cut loose.</summary>
        internal static IEnumerable<Item> LootNear(Character charge, float range, double now)
        {
            float range2 = range * range;
            foreach (var pair in dropped)
            {
                var item = pair.Key;
                if (pair.Value.Charge != charge || !IsLoose(item)) { continue; }
                if (Vector2.DistanceSquared(item.WorldPosition, charge.WorldPosition) > range2) { continue; }
                yield return item;
            }
            foreach (var pair in looseSince)
            {
                var item = pair.Key;
                if (now - pair.Value < LooseDelay || !IsLoose(item) || dropped.ContainsKey(item)) { continue; }
                if (Vector2.DistanceSquared(item.WorldPosition, charge.WorldPosition) > range2) { continue; }
                yield return item;
            }
        }

        /// <summary>Minerals still on the walls near the charge.</summary>
        internal static IEnumerable<Item> MineralsNear(Character charge, float range)
        {
            float range2 = range * range;
            foreach (var item in resources)
            {
                if (!IsAttachedMineral(item)) { continue; }
                if (Vector2.DistanceSquared(item.WorldPosition, charge.WorldPosition) > range2) { continue; }
                yield return item;
            }
        }

        internal static bool ClaimedByOther(Item item, Character bot) =>
            claims.TryGetValue(item, out var by) && by != bot && !by.Removed && !by.IsDead;

        internal static void Claim(Item item, Character bot) { if (item != null) { claims[item] = bot; } }

        internal static void Release(Item item, Character bot)
        {
            if (item != null && claims.TryGetValue(item, out var by) && by == bot) { claims.Remove(item); }
        }

        internal static double DownedFor(Character charge, double now) =>
            downedSince.TryGetValue(charge, out double since) ? now - since : 0.0;

        private static readonly Dictionary<Character, double> treatedAt = new Dictionary<Character, double>();
        private const double TreatMemory = 20.0;

        internal static void NoteTreating(Character patient)
        {
            if (treatedAt.Count > 64) { treatedAt.Clear(); }
            treatedAt[patient] = Timing.TotalTime;
        }

        /// <summary>Somebody out there was at it within the last seconds.</summary>
        internal static bool TreatedLately(Character patient, double now) => treatedAt.TryGetValue(patient, out double at) && now - at < TreatMemory;

        internal static void GaveUpTreating(Character charge) => treatGaveUp[charge] = Timing.TotalTime;

        internal static bool TreatGaveUp(Character charge, double now) =>
            treatGaveUp.TryGetValue(charge, out double when) && now - when < GaveUpMemory;

        /// <summary>Called for every bot from <see cref="Patches.SortObjectivesPrefix"/>; runs twice a second.</summary>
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

        // ---------------------------------------------------------------- patches

        /// <summary>The escort order has no vanilla objective: build ours (on clients too, so no error is logged).</summary>
        public static bool CreateObjectivePrefix(AIObjectiveManager __instance, Order order, float priorityModifier, Character ___character, ref AIObjective __result)
        {
            try
            {
                if (order == null || order.IsDismissal) { return true; }
                if (order.Identifier == Mining.OrderId)
                {
                    __result = ___character == null ? null : Mining.Create(___character, __instance, order, priorityModifier);
                    return false;
                }
                if (order.Identifier == Haul.OrderId)
                {
                    __result = ___character == null || order.TargetEntity is not Item ? null : Haul.Create(___character, __instance, order, priorityModifier);
                    return false;
                }
                if (order.Identifier == SiteWork.OrderId)
                {
                    __result = ___character == null ? null : SiteWork.Create(___character, __instance, order, priorityModifier);
                    return false;
                }
                if (order.Identifier != OrderId) { return true; }
                var giver = order.OrderGiver;
                if (___character == null || giver == ___character)
                {
                    __result = null;
                    return false;
                }
                // No giver: a campaign save restored the order before the player spawned; the objective finds them later.
                __result = new AIObjectiveEscort(___character, __instance, giver, order.Option, priorityModifier);
                return false;
            }
            catch (Exception e)
            {
                Patches.Log("Escort.CreateObjective", e);
                return true;
            }
        }

        /// <summary>
        /// Like vanilla followers, an escort fights back while keeping up with its charge instead of chasing or fleeing:
        /// only a guard engaging a threat within the leash moves on its own terms. Retreating (no weapon) stays vanilla.
        /// </summary>
        public static bool CombatMovePrefix(AIObjectiveCombat __instance, float deltaTime)
        {
            try
            {
                if (!Config.IsAuthority || !Config.Enabled || !Settings.Enabled) { return true; }
                if (__instance.Mode == AIObjectiveCombat.CombatMode.Retreat) { return true; }
                var enemy = __instance.Enemy;
                var bot = __instance.character;
                if (enemy == null || enemy.IsPlayer || bot == null || !bot.IsOnPlayerTeam) { return true; }
                var escort = Of(bot);
                // Aboard (gathering at the airlock) the crew fights intruders as usual.
                // In the field; or still out in the water while the charge is going (or gone) back in: keep up with them.
                if (escort == null || escort.Charge == null || escort.Charge == enemy) { return true; }
                if (!escort.InField && !(bot.CurrentHull == null && (escort.IsOut || escort.Returning))) { return true; }
                if (escort.InField && escort.Role == EscortRole.Guard && __instance.Mode == AIObjectiveCombat.CombatMode.Offensive && escort.WithinLeash(enemy))
                {
                    return !escort.CombatStation(__instance, enemy, deltaTime);
                }
                var follow = escort.FollowForCombat();
                if (follow == null) { return true; }
                if (!follow.IsCloseEnough) { __instance.isMoving = true; }
                follow.FaceTargetOnCompleted = false;
                follow.ForceAct(deltaTime);
                if (!bot.AnimController.InWater && __instance.IsEnemyClose(300f) && bot.AIController is HumanAIController ai)
                {
                    ai.FaceTarget(enemy);
                    ai.AutoFaceMovement = false;
                    if (!follow.ShouldRun(true)) { __instance.ForceWalkTemporarily = true; }
                }
                return false;
            }
            catch (Exception e)
            {
                Patches.Log("Escort.CombatMove", e);
                return true;
            }
        }

        /// <summary>Notes whether the item leaves the player's own inventory (the drop itself clears that).</summary>
        public static void DropPrefix(Item __instance, Character dropper, out bool __state)
        {
            __state = false;
            try
            {
                if (!Config.IsAuthority || __instance == null || dropper == null || dropper.IsBot || __instance.Removed) { return; }
                // Thrown flares, glowsticks, grenades are put to use, not handed over.
                if (__instance.GetComponent<Throwable>() != null) { return; }
                __state = __instance.GetRootInventoryOwner() == dropper;
            }
            catch (Exception e) { Patches.Log("Escort.Drop", e); }
        }

        /// <summary>
        /// The player dropped something on the ground (not just moved it between containers) while out with a helper:
        /// the helper may pick it up and carry it home.
        /// </summary>
        public static void DropPostfix(Item __instance, Character dropper, bool __state)
        {
            try
            {
                if (!__state || __instance.Removed || __instance.ParentInventory != null || !IsAway(dropper)) { return; }
                foreach (var c in Character.CharacterList)
                {
                    if (!c.IsBot || c.Removed || c.IsDead) { continue; }
                    if (Of(c) is AIObjectiveEscort escort && escort.Charge == dropper && escort.Role == EscortRole.Assist)
                    {
                        dropped[__instance] = (dropper, Timing.TotalTime);
                        return;
                    }
                }
            }
            catch (Exception e) { Patches.Log("Escort.Drop", e); }
        }

        /// <summary>
        /// Vanilla treats any order as "busy with an order" (bots then walk through burning or flooded rooms on their own
        /// work, don't come to help a crewmate under attack, never pause). An escort waiting aboard isn't.
        /// </summary>
        public static void HasOrdersPostfix(AIObjectiveManager __instance, ref bool __result)
        {
            try
            {
                if (__result && Config.IsAuthority && !HasActiveOrders(__instance)) { __result = false; }
            }
            catch (Exception e) { Patches.Log("Escort.HasOrders", e); }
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
            DebugConsole.NewMessage($"[CWP 陪同] {bot.Name}：{text}", color ?? Color.LightGreen);
    }
}
