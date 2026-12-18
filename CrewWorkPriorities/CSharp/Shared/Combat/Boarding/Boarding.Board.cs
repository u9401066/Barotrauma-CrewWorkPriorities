// 2.22.2 K3 (SPEC-2.22.2-ADDENDUM §20.1, §4.4, §4.7): the Boarding kind's callbacks (board-solved), and the helpers the
// Extract kind shares: the bot's kit (a ranged weapon with rounds, armour, a suit), the way over, the rescuer's own risk
// under the Life cap, and the risk abort of a holder (cap × 1.25 for 2 s).
// Ref R11, R12 (rules of engagement, danger first: the Life cap and the abort); Ref R19: HumanAIController.cs
// HasDivingSuit, Submarine.cs IsConnectedTo, Hull.cs ConnectedGaps (API use).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The Boarding kind on the work board (§20.1): who may follow the player, at what cost, and what a grant does.</summary>
    internal static partial class Boarding
    {
        /// <summary>A bot's kit for going over, read at most once a second per bot.</summary>
        internal readonly struct Kit
        {
            /// <summary>Carries a ranged weapon with rounds (loaded or spare), as the escort's HasRounds asks.</summary>
            public readonly bool Armed;
            /// <summary>The weapon's name ("" unarmed).</summary>
            public readonly string Weapon;
            /// <summary>The armour it wears ("" none): an "armor"-tagged item or an ItemRoles.Armour one worn.</summary>
            public readonly string Armour;
            /// <summary>Wears a pressure suit with air, or one is to be had aboard (OutsideRescue.SuitObtainable).</summary>
            public readonly bool Suit;
            /// <summary>Game seconds of the reading.</summary>
            public readonly double At;

            /// <summary>Builds a reading.</summary>
            public Kit(bool armed, string weapon, string armour, bool suit, double at)
            {
                Armed = armed;
                Weapon = weapon ?? "";
                Armour = armour ?? "";
                Suit = suit;
                At = at;
            }
        }

        /// <summary>The worn armour's tag in vanilla (bodyarmor: tags="smallitem,clothing,armor").</summary>
        private static readonly Identifier ArmourTag = "armor".ToIdentifier();
        /// <summary>The abort's margin over the cap (§4.7: cap × 1.25).</summary>
        private const float AbortMargin = 1.25f;
        /// <summary>The abort's hold (s): over the margin this long (§4.7).</summary>
        private const double AbortAfter = 2.0;
        /// <summary>Seconds a bot without a suit on needs to put one on (added to its walk when the way has a water leg).</summary>
        private const float SuitUpSeconds = 10f;

        /// <summary>The kit per bot (refreshed once a second).</summary>
        private static readonly Dictionary<Character, Kit> kits = new Dictionary<Character, Kit>();
        /// <summary>2.22.5 (W1): "carries a gun with rounds" per character, once a second, for those whose whole kit is not needed (the fighters near a water charge).</summary>
        private static readonly Dictionary<Character, (double At, bool Armed)> armed = new Dictionary<Character, (double, bool)>();
        /// <summary>When each lease (by id) first went over the cap × 1.25 (the abort).</summary>
        private static readonly Dictionary<int, double> overSince = new Dictionary<int, double>();
        /// <summary>The events already announced on the radio (one speaker per event, §9.2).</summary>
        private static readonly HashSet<string> said = new HashSet<string>();
        /// <summary>Scratch: the leases the abort ends this tick.</summary>
        private static readonly List<(BoardLease Lease, string Why)> aborting = new List<(BoardLease, string)>();

        /// <summary>The Boarding kind's spec: board-solved; the escort's guard objective is its action (Escort.SendGuard).</summary>
        internal static KindSpec Spec() => new KindSpec(WorkKind.Boarding)
        {
            Solver = KindSolver.Board,
            When = On,
            NeedOf = NeedOf,
            Cost = Cost,
            Appraise = Appraise,
            OnGrant = Granted,
            OnEnd = Ended,
        };

        /// <summary>&lt;IncidentFixes boarding&gt;.</summary>
        private static bool On() => Fixes.IncidentBoarding.On;

        /// <summary>The free test: far work (a tethered bot refuses it), fit, not a caregiver (kept for the downed), no claim.</summary>
        private static FreeNeed NeedOf(WorkOffer offer) => new FreeNeed(WorkKind.Boarding, WorkClass.Life, float.NaN, null, FreeFlags.Far,
            FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.Caregiver | FreeClaims.FireTeam | FreeClaims.Rescuer | FreeClaims.Buddy | FreeClaims.Breach);

        /// <summary>The bot's seconds to the player (+infinity: infeasible, <see cref="WhyNot"/> or the cover's tenure says why).</summary>
        private static float Cost(Character bot, WorkOffer offer) =>
            TenureHold(bot, offer.Key) == null && WhyNot(bot, offer, out float seconds) == null ? seconds : float.PositiveInfinity;

        /// <summary>Cells of another bot the cover's tenure kept closed this round (8C-5; the round line and the live check read it).</summary>
        internal static int TenureKept { get; private set; }

        /// <summary>
        /// 2.22.8 K5 (FIXPLAN-1218 8C-5, &lt;IncidentFixes covertenure&gt;): why <paramref name="bot"/> may not take the cover
        /// <paramref name="key"/> (Boarding or Extract) from its live holder now: the holder keeps it for LeaseRules.CoverTenure
        /// s after its grant, LeaseRules.CoverPrepareTenure while its escort still prepares, never once it is down. Null: it may
        /// (no holder, a parked one, the bot holds it itself, the switch is off, or the tenure is over). The Life class has no tenure and every
        /// cover is an emergency (LeaseRules.Emergency), so the solve moved the cover at will; this closes the other cells.
        /// </summary>
        internal static string TenureHold(Character bot, in WorkKey key)
        {
            if (!Fixes.IncidentCoverTenure.On) { return null; }
            var lease = Leases.Holder(key);
            var holder = lease?.Bot;
            if (lease == null || !lease.Live || lease.State == LeaseState.Parked || holder == null || holder == bot) { return null; }
            bool down = holder.Removed || holder.IsDead || holder.IsIncapacitated;
            bool preparing = lease.Objective is AIObjectiveEscort escort && escort.Preparing;
            if (!LeaseRules.KeepsCover(lease.GrantedAt, Timing.TotalTime, preparing, down)) { return null; }
            TenureKept++;
            return preparing ? $"{holder.Name} 剛接手，還在準備（covertenure）" : $"{holder.Name} 剛接手（{LeaseRules.CoverTenure:0} 秒內不換人，covertenure）";
        }

        /// <summary>
        /// §20.1's feasible cells: the vessel not Working; the bot managed, fit, not the player, not on another of his places;
        /// armed with a ranged weapon that has rounds; at home or already at the vessel; a suit when the way has a water leg.
        /// Null: feasible, <paramref name="seconds"/> its walk.
        /// </summary>
        private static string WhyNot(Character bot, in WorkOffer offer, out float seconds)
        {
            seconds = float.PositiveInfinity;
            var cover = CoverOf(offer.Key);
            if (cover == null || cover.Player.Removed) { return "玩家不需要掩護了"; }
            // 2.22.5 (W1): a water cover (Vessel 0) takes the water way (Boarding.WaterWay.cs).
            if (cover.Vessel == 0) { return WaterWhyNot(bot, offer, cover, out seconds, out _); }
            if (cover.Blocked) { return Firing; }
            if (bot == null || bot == cover.Player || !Config.IsManagedBot(bot) || bot.IsIncapacitated) { return "不能派"; }
            if (Casualty.IsWounded(bot) || Triage.OffDuty(bot)) { return "自己受傷"; }
            for (int i = 1; i <= cover.Hands; i++)
            {
                if (i != offer.Key.Sub && Leases.Holder(KeyOf(cover.Player, i))?.Bot == bot) { return "已經在登艦隊裡"; }
            }
            var kit = KitOf(bot);
            if (!kit.Armed) { return "沒有有子彈的槍"; }
            return Way(bot, cover.Player, cover.Vessel, kit, out seconds);
        }

        /// <summary>
        /// The way from the bot to <paramref name="target"/> on the vessel: from home or already at the vessel; a suit when
        /// the vessel isn't docked to ours (Submarine.IsConnectedTo, ds_all.cs 58824 @ v1.15.40.0), and then not while the
        /// StayInside window holds the crew in (C21). Null: a way, in seconds.
        /// </summary>
        internal static string Way(Character bot, Character target, int vessel, in Kit kit, out float seconds)
        {
            seconds = float.PositiveInfinity;
            bool there = Sides.VesselOf(bot)?.ID == vessel;
            if (!there && !HomeScope.IsAtHome(bot)) { return "不在船上，也不在敵船旁"; }
            var sub = Entity.FindEntityByID((ushort)vessel) as Submarine;
            bool wet = !there && !(sub != null && Submarine.MainSub != null && sub.IsConnectedTo(Submarine.MainSub));
            if (wet && !kit.Suit) { return "要出水但沒有能穿的潛水衣"; }
            // §4.4's hard rule (C21): an outside leg while StayInside's window is open, unless the vessel is Contained or later.
            if (wet && StayInside.Holds != null && !StayInside.BoardSortieMayGo(target)) { return "禁止出艙：敵船開火中"; }
            var hull = target.CurrentHull ?? target.AnimController?.CurrentHull;
            // 2.22.2 review fix (A7): a Life offer, so the running speed, as the board's shared appraisal.
            float walk = hull != null ? HullChart.Seconds(bot, hull, running: true, out _) : HullChart.Seconds(bot.WorldPosition, target.WorldPosition, bot.IsProtectedFromPressure);
            if (float.IsInfinity(walk) || float.IsNaN(walk)) { return "走不到"; }
            seconds = walk + (wet && !bot.IsProtectedFromPressure ? SuitUpSeconds : 0f);
            return null;
        }

        /// <summary>The cell's appraisal: the walk, the rescuer's own risk on the way and at the site, blocked over the Life cap.</summary>
        private static Appraisal Appraise(Character bot, WorkOffer offer)
        {
            // 2.22.8 K5 (8C-5): the holder keeps the cover for its tenure (no other bot's cell opens).
            if (TenureHold(bot, offer.Key) is string kept) { return Appraisal.Blocked(kept); }
            // 2.22.5 (W1): a water cover's cell: the walk to an exit, the swim and the outside terms (Boarding.WaterWay.cs).
            if (CoverOf(offer.Key) is Cover { Vessel: 0 } water) { return WaterAppraise(bot, offer, water); }
            if (WhyNot(bot, offer, out float seconds) is string why) { return Appraisal.Blocked(why); }
            return Appraised(bot, offer, seconds, CoverSeconds);
        }

        /// <summary>
        /// §4.4: the risk of the route and the site (HazardMap, K2's terms), feasible only within the Life cap for the lives the
        /// offer can save (Risk.WithinCap: R ≤ min(RiskCapLife, RoeShare × S·q)).
        /// </summary>
        internal static Appraisal Appraised(Character bot, in WorkOffer offer, float seconds, float workSeconds)
        {
            // Running (A7). The hard rules' block is not read here: Way applies StayInside's rule itself (C21), and a crushing
            // room's pressure term alone is over every cap.
            var parts = HazardMap.Appraise(bot, offer.SiteHull, workSeconds, running: true, fireWork: false, out _);
            float risk = Combined(parts);
            if (!Risk.WithinCap(WorkClass.Life, risk, offer.Stake.Lives * offer.Stake.Q, Weights.Default, out string why)) { return Appraisal.Blocked(why ?? "自身風險太高"); }
            return new Appraisal(seconds, false, risk, parts, 0f, 0f);
        }

        /// <summary>The holder's own risk now (HazardMap.RiskOf, combined): the grant's line and the abort.</summary>
        /// <remarks>2.22.2 review (spec-1): with the sole-skill surcharge, as the board's grant now prices it (WorkBoard.Cells.Shared).</remarks>
        internal static float RiskNow(BoardLease lease) => Risk.Total(PartsNow(lease), HazardMap.CapabilityLives(lease.Bot));

        /// <summary>
        /// The holder's risk terms now: HazardMap.RiskOf, or (2.22.5 W1) for a water cover's lease the way out to the charge
        /// and the swim with the outside hostile term (<see cref="WaterParts"/>), which a room-based route cannot see.
        /// </summary>
        private static RiskParts PartsNow(BoardLease lease) =>
            lease.Kind == WorkKind.Boarding && CoverOf(lease.Key) is Cover { Vessel: 0 } water ? WaterParts(lease.Bot, water) : HazardMap.RiskOf(lease.Bot, lease);

        /// <summary>The terms combined (Risk.Combine: 1 − Π(1 − p)); the one call, so lint R25 (item Combine) counts one line.</summary>
        private static float Combined(in RiskParts parts) => Risk.Combine(parts);

        /// <summary>
        /// Granted: the guard escort for the player (Escort.SendGuard: suit, gun, follow, fight, drag him home if he goes down),
        /// bound to the lease; the journal line and, once per player and vessel, the radio line.
        /// </summary>
        private static void Granted(BoardLease lease)
        {
            var cover = CoverOf(lease.Key);
            if (cover == null || cover.Player.Removed || cover.Player.IsDead)
            {
                Leases.Release(lease, LeaseEnd.Released, "玩家不需要掩護了");
                return;
            }
            var player = cover.Player;
            bool water = cover.Vessel == 0;
            var objective = Escort.SendGuard(lease.Bot, player, false, water ? $"船外支援 {player.Name}" : $"登艦掩護 {player.Name}", cover.Vessel);
            if (objective == null)
            {
                Leases.Release(lease, LeaseEnd.Released, "派不出去");
                return;
            }
            Executor.Bind(lease, objective);
            // 2.22.5 (W1): a water cover's grant has its own line (water.go, the journal's threats and q; Boarding.WaterLines.cs).
            if (water)
            {
                Water.Granted(lease, cover);
                return;
            }
            Grants++;
            var kit = KitOf(lease.Bot);
            var hull = player.CurrentHull ?? player.AnimController?.CurrentHull;
            float risk = RiskNow(lease);
            string gear = kit.Armour.Length > 0 ? $"{kit.Armour}、{kit.Weapon}" : kit.Weapon;
            Journal.Note(Tag, $"{player.Name} 在敵船 {cover.VesselName} {HullChart.RoomName(hull)}（敵人 {cover.Aboard}：{HostileNames(cover.Vessel)}）→ " +
                $"{lease.Bot.Name}（{gear}；自身風險 {risk:0.00}）跟進", always: true);
            string evt = $"board:{cover.Vessel}:{player.ID}";
            if (said.Add(evt))
            {
                Speech.Say(lease.Bot, Talk.Report, Topic.Escort, Lines.Get("vessel.board", "我跟你上敵船，掩護你！"), $"cwpboard{player.ID}", evt,
                    lease.Offer.Stake, 60f, crew: true);
            }
        }

        /// <summary>Ended: the sortie ends (at home), or stays as the crew's own escort when the bot is already over there.</summary>
        /// <remarks>2.22.5 (W1): a water lease released because the enemy craft fires (StayInside) brings its holder home too.</remarks>
        private static void Ended(BoardLease lease, LeaseEnd end, string why) =>
            Escort.EndBoardSortie(lease?.Bot, lease?.Objective, why, Water.Ends(lease, why) || Boarding.Retreats(why));

        /// <summary>"Tera Meza 步槍、Margeret Severance" (up to 3 able hostiles aboard, each with the weapon in hand).</summary>
        internal static string HostileNames(int vessel)
        {
            var names = new List<string>();
            foreach (var c in Character.CharacterList)
            {
                if (!Sides.AbleHostile(c) || (c.CurrentHull ?? c.AnimController?.CurrentHull)?.Submarine?.ID != vessel) { continue; }
                if (names.Count == 3)
                {
                    names.Add("…");
                    break;
                }
                string weapon = "";
                foreach (var item in c.HeldItems)
                {
                    if (item != null && Weapons.IsWeapon(item)) { weapon = " " + item.Name; break; }
                }
                names.Add(c.Name + weapon);
            }
            return names.Count == 0 ? "—" : string.Join("、", names);
        }

        /// <summary>The bot's kit (cached for a second: the suit test scans the items aboard).</summary>
        internal static Kit KitOf(Character bot)
        {
            double now = Timing.TotalTime;
            if (kits.TryGetValue(bot, out var kit) && now - kit.At < 1.0) { return kit; }
            var gun = RoundsGun(bot);
            bool suit = HumanAIController.HasDivingSuit(bot, OutsideRescue.MinTank, true, true) || OutsideRescue.SuitObtainable(bot);
            kit = new Kit(gun != null, gun?.Name, ArmourOf(bot), suit, now);
            if (kits.Count > 64) { kits.Clear(); }
            kits[bot] = kit;
            return kit;
        }

        /// <summary>The first ranged weapon the character carries that is loaded or has spare rounds (null: none); the escort's HasRounds.</summary>
        private static Item RoundsGun(Character bot)
        {
            if (bot.Inventory == null) { return null; }
            foreach (var item in bot.Inventory.FindAllItems(recursive: true))
            {
                var info = Weapons.IsWeapon(item) ? Weapons.Get(item) : null;
                if (info == null || !info.Ranged) { continue; }
                if (Armory.IsLoaded(item, bot, info) || Armory.SpareAmmo(bot, info) > 0f) { return item; }
            }
            return null;
        }

        /// <summary>
        /// 2.22.5 (W1): <see cref="Kit.Armed"/> without the suit test (which scans the items aboard): from a fresh kit when
        /// there is one, else the gun alone, once a second per character.
        /// </summary>
        private static bool ArmedNow(Character c)
        {
            double now = Timing.TotalTime;
            if (kits.TryGetValue(c, out var kit) && now - kit.At < 1.0) { return kit.Armed; }
            if (armed.TryGetValue(c, out var a) && now - a.At < 1.0) { return a.Armed; }
            bool yes = RoundsGun(c) != null;
            if (armed.Count > 64) { armed.Clear(); }
            armed[c] = (now, yes);
            return yes;
        }

        /// <summary>The armour the bot wears (outer and inner clothes, head): an "armor"-tagged item or one ItemRoles calls Armour; "" none.</summary>
        private static string ArmourOf(Character bot)
        {
            var inv = bot.Inventory;
            if (inv == null) { return ""; }
            foreach (var slot in new[] { InvSlotType.OuterClothes, InvSlotType.InnerClothes, InvSlotType.Head })
            {
                var item = inv.GetItemInLimbSlot(slot);
                if (item != null && (item.HasTag(ArmourTag) || (ItemRoles.Of(item.Prefab.Identifier) & ItemRole.Armour) != 0)) { return item.Name; }
            }
            return "";
        }

        /// <summary>
        /// §4.7 for the Boarding and Extract holders (not actuated, so not Actuator.Watch's): a holder whose own risk now
        /// (HazardMap.RiskOf) stays over the Life cap × 1.25 for 2 s is pulled back with one radio line. The party never
        /// leaves a downed player alone while an Extract lease holds him.
        /// </summary>
        private static void Watch(double now)
        {
            watchedAt = now;
            aborting.Clear();
            foreach (var lease in Leases.Table)
            {
                if (lease == null || !lease.Live || lease.Bot == null || (lease.Kind != WorkKind.Boarding && lease.Kind != WorkKind.Extract)) { continue; }
                float risk = RiskNow(lease);
                float savable = lease.Offer.Stake.Lives * lease.Offer.Stake.Q;
                if (Risk.WithinCap(WorkClass.Life, risk / AbortMargin, savable, Weights.Default, out string why))
                {
                    overSince.Remove(lease.Id);
                    continue;
                }
                if (!overSince.TryGetValue(lease.Id, out double since)) { overSince[lease.Id] = since = now; }
                if (now - since < AbortAfter || Guarding(lease)) { continue; }
                // Risk.WithinCap's why starts with Actuator.RiskWhy ("太危險："), so FailMemory gives it the danger cool-down.
                aborting.Add((lease, why ?? Actuator.RiskWhy + "自身風險太高"));
            }
            foreach (var (lease, why) in aborting)
            {
                overSince.Remove(lease.Id);
                var bot = lease.Bot;
                string room = Actuator.RoomWords(bot.CurrentHull);
                // 2.22.2 review (consistency-3): the radio names the hazard in the speech language, not the cap's numbers.
                string said = Actuator.TermWords(PartsNow(lease));
                FailMemory.Note(bot, lease.Key, EndCause.Revoked, now, why);
                Leases.Release(lease, LeaseEnd.Released, why);
                Speech.Say(bot, Talk.Alert, Topic.Escort, Lines.Get("vessel.abort", "[room]太危險了（[why]），我先退出來！", ("room", room), ("why", said)),
                    $"cwpabort{bot.ID}", $"abort:{lease.Key.Kind}:{lease.Key.Target}", lease.Offer.Stake, 30f);
            }
            aborting.Clear();
        }

        /// <summary>A Boarding holder whose player is down and held by an Extract lease: it stays (§20.1).</summary>
        private static bool Guarding(BoardLease lease) =>
            lease.Kind == WorkKind.Boarding && Entity.FindEntityByID((ushort)lease.Key.Target) is Character player && player.IsIncapacitated &&
            Leases.Holder(new WorkKey(WorkKind.Extract, player.ID)) != null;
    }
}
