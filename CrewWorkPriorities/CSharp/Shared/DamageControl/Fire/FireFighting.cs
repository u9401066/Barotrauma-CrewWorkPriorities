using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Fire alarm. Vanilla bots only fight fires they have seen themselves, at whatever rank the task has, so repairs,
    /// the reactor or their own burns win and they walk past extinguishers while the fire spreads. Every burning room
    /// the crew knows about (<see cref="Awareness"/>) is passed on to the managed crew who know it, and enough
    /// fire-fighters (nearest, already at it or holding an extinguisher first) put it out ahead of routine work. It's a
    /// team: at least two, and no more than there are extinguishers with something in them. Once it's complete the rest
    /// of the crew stays at its work instead of running for an extinguisher too (unless the fire is in its own room).
    /// 2.20.6: home's fires, our station's too while it is joined (a fire is life-critical work wherever it is at home, so
    /// it is not held behind the sub's); <see cref="Active"/> keeps meaning a fire aboard the sub.
    /// </summary>
    internal static partial class FireFighting
    {
        internal static Module Register() => new Module("滅火")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("FireTeam", Settings.Load) },
            Patches = p =>
            {
                // 2.22.2 M4: the extinguisher choice is the postfix of FireSafety's one AIObjectiveExtinguishFire.Act patch, and
                // holding on to the extinguisher while a fire is known runs inside DivingGear's one UnequipUnnecessaryItems patch.
            }
        };

        /// <summary>&lt;FireTeam&gt;: who goes to a fire.</summary>
        internal static class Settings
        {
            public static int MinTeam = 2;
            public static bool HoldBack = true;

            public static void Load(SectionReader r)
            {
                MinTeam = r.Int("minteam", 2, 1, 6);
                HoldBack = r.Bool("holdback", true);
            }
        }


        private static readonly Identifier ExtinguishFires = "extinguishfires".ToIdentifier();
        /// <summary>One fire-fighter per this much fire width (px), and at least one per burning room.</summary>
        private const float WidthPerHand = 150f;
        /// <summary>Fire-fighters stay assigned this long after the last flame (an overheating reactor relights it).</summary>
        private const double HoldTime = 10.0;

        private static List<Hull> burning => Mine.burning;
        private static HashSet<Character> assigned => Mine.assigned;
        /// <summary>The hands each burning room gets (with fire safety), as worked out at the last refresh.</summary>
        private static Dictionary<Hull, int> teams => Mine.teams;
        private static ConditionalWeakTable<AIObjective, object> tuned => Lasting.tuned;
        private static readonly object Marker = new object();
        private static ref double lastFireTime => ref Mine.lastFireTime;
        private static ref bool wasBurning => ref Mine.wasBurning;
        private static ref bool teamComplete => ref Mine.teamComplete;
        private static ref bool healthyCandidate => ref Mine.healthyCandidate;
        private static ref bool subFire => ref Mine.subFire;
        private static ref bool stationFire => ref Mine.stationFire;

        /// <summary>Someone for the fire team who isn't badly hurt (the badly hurt then leave fires to them).</summary>
        public static bool HasHealthyCandidate => healthyCandidate;

        /// <summary>Some room aboard the sub is burning right now (the sub's meaning: departure, the crisis, the away alert).</summary>
        public static bool Active => subFire;

        /// <summary>Some known fire at home, the sub's or our joined station's (what the fire team works on).</summary>
        public static bool Burning => burning.Count > 0;

        /// <summary>A known fire in that home place right now.</summary>
        internal static bool ActiveAt(HomePlace place) => place == HomePlace.Sub ? subFire : place == HomePlace.Station && stationFire;

        /// <summary>Above every task and repair, below an overheating reactor, diving gear and rescuing the downed.</summary>
        public static float Priority => Math.Min(Config.TopPriority + 0.4f, AIObjectiveManager.LowestOrderPriority - 0.2f);

        public static bool IsAssigned(Character character) => assigned.Contains(character);

        /// <summary>The hands this burning room's fire gets (its share of the team, extra hands included; 0: none, or contained).</summary>
        internal static int TeamFor(Hull hull) => hull != null && teams.TryGetValue(hull, out int n) ? n : 0;

        /// <summary>The bot knows of a room burning right now.</summary>
        internal static bool KnowsFire(Character c) => c != null && burning.Any(h => Awareness.Knows(c, Awareness.Kind.Fire, h));

        /// <summary>
        /// The fire team is complete, and this bot isn't part of it nor in a burning room: back to its work. 2.22.8 (K1): with
        /// the board granting the team, a member's own vanilla fire-fighting loop is held at 0 too (its AIObjectiveFireTeam
        /// fights its leased room; the loop would pick its own), through the same PriorityRules line.
        /// </summary>
        public static bool HoldsBack(Character character) =>
            (BoardDecides && assigned.Contains(character)) ||
            (Settings.HoldBack && teamComplete && Burning && !assigned.Contains(character) && !burning.Contains(character.CurrentHull));

        /// <summary>A fallback fire-fighting entry the bot runs anyway because it was picked for the fire (the 2.20.7 team only: the board's hands run AIObjectiveFireTeam).</summary>
        public static bool Wants(Character character, TaskEntry entry) => entry.Order == ExtinguishFires && assigned.Contains(character) && !BoardDecides;

        public static void Reset()
        {
            burning.Clear();
            assigned.Clear();
            teams.Clear();
            lastFireTime = double.NegativeInfinity;
            wasBurning = teamComplete = healthyCandidate = subFire = stationFire = false;
            ResetLeases();
            ResetClocks();
            ResetBoard();
        }

        /// <summary>
        /// Once a second (Wiring): the burning rooms, the team, (2.21.1) the fires' clocks, and (2.21.0, claims on) the team's
        /// leases. 2.22.8 (K1): with the board granting the team (&lt;BoardFixes fireboard&gt;) the board refresh replaces the
        /// 2.20.7 pick, and the ClaimBook holds nothing. 2.22.9 review (removal-1, D1): fireboard on but the FireTeam kind not
        /// on (board off or shadow, kind isolated): nobody is picked, vanilla fights the fire; the old team runs only with
        /// fireboard off (Tier B, kept until 2.22.10).
        /// </summary>
        public static void Refresh()
        {
            if (BoardDecides) { RefreshBoard(); }
            else if (FireBoardRound) { RefreshToVanilla(); }
            else { RefreshTeam(); }
            UpdateClocks();
            SyncLeases();
        }

        /// <summary>The 2.20.7 fire team: who knows which fire, how many it needs, who is added.</summary>
        private static void RefreshTeam()
        {
            burning.Clear();
            float width = 0f;
            foreach (var hull in Hull.HullList)
            {
                if (hull.FireSources.Count == 0 || !HomeScope.IsHome(hull.Submarine) || !Awareness.Known(Awareness.Kind.Fire, hull)) { continue; }
                burning.Add(hull);
                width += hull.FireSources.Sum(fs => fs.Size.X);
            }
            subFire = burning.Any(h => WorldState.IsCrewSub(h.Submarine));
            stationFire = burning.Any(h => HomeScope.PlaceOf(h.Submarine) == HomePlace.Station);
            double now = GameClock.Now;
            if (burning.Count == 0)
            {
                teams.Clear();
                if (wasBurning && Config.IsAuthority) { Log.Line("[CWP] 火已撲滅", Color.LightGreen); }
                wasBurning = teamComplete = healthyCandidate = false;
                FireSafety.UpdateRooms(burning, h => 0);
                if (now - lastFireTime >= HoldTime) { assigned.Clear(); }
                return;
            }
            lastFireTime = now;
            wasBurning = true;
            if (!Config.IsAuthority) { return; }
            Reveal();

            var pool = new List<Character>();
            foreach (var c in Character.CharacterList) { if (Eligible(c, out _)) { pool.Add(c); } }
            healthyCandidate = pool.Any(c => !Casualty.IsWounded(c));
            // Fire safety: which fires can be won, by how many who could fight each safely.
            FireSafety.UpdateRooms(burning, h => pool.Count(c => FireSafety.Fightable(c, h, out _)));
            assigned.RemoveWhere(c => !IsCandidate(c, out _));
            // 2.21.1 (4b, teamleased): a member whose claim was refused leaves the team; only members holding a lease count.
            int counted = CountedMembers();
            // Someone without an extinguisher only gets in the way (and burnt).
            int needed = Needed(width, pool);
            int working = Extinguishers.WorkingAtHome();
            needed = FireSafety.On ? Math.Min(needed, working) : Math.Max(1, Math.Min(needed, working));
            teamComplete = counted >= needed;
            if (teamComplete) { return; }
            // Where a working extinguisher can be fetched (vanilla searches the bot's own side of the dock).
            var fetchable = new HashSet<HomePlace>(Extinguishers.AtHome()
                .Where(i => i.ConditionPercentage > 5f && i.GetRootInventoryOwner() is not Character).Select(i => HomeScope.PlaceOf(i.Submarine)));
            var added = Character.CharacterList
                .Where(c => !assigned.Contains(c) && !LostLease(c))
                .Select(c => (c, ok: IsCandidate(c, out bool primary), primary))
                .Where(p => p.ok)
                // The bot running an overheating reactor stays on it (that's what keeps relighting the fire).
                .OrderBy(p => DamageControl.IsOverheatHand(p.c))
                // The badly hurt only when nobody else is left; then those without a more urgent damage-control job.
                .ThenBy(p => Casualty.IsWounded(p.c))
                .ThenBy(p => Dispatch.HasDuty(p.c))
                .ThenByDescending(p => p.primary)
                .ThenByDescending(p => IsExtinguishing(p.c))
                .ThenByDescending(p => Carries(p.c))
                // At home: one that can fetch an extinguisher on its side of the dock first, the same place as the fire 30 m closer.
                .ThenBy(p => HomeScope.BotScore(Distance(p.c), SamePlace(p.c), Carries(p.c), fetchable.Contains(HomeScope.PlaceOf(p.c.Submarine)), caregiver: false))
                .Take(needed - counted)
                .Select(p => p.c)
                .ToList();
            if (added.Count == 0) { return; }
            assigned.UnionWith(added);
            counted += added.Count;
            teamComplete = counted >= needed;
            string rooms = string.Join("、", burning.Select(h => (HomeScope.PlaceOf(h.Submarine) == HomePlace.Station ? "哨站" : "") + (h.DisplayName?.Value ?? h.ToString())));
            Log.Line($"[CWP] 火警：{rooms}（火勢 {width:0}px）→ 滅火班 {counted}/{needed} 人（能用的滅火器 {working} 支）：{string.Join("、", assigned.Select(c => c.Name))}", Color.Orange);
            var others = assigned.Where(c => c != added[0]).Select(c => c.DisplayName).ToList();
            Speech.Say(added[0], Talk.Report, Topic.Damage, $"{rooms}失火，我{(others.Count > 0 ? $"和{string.Join("、", others)}" : "")}去滅火，其他人繼續工作！", "cwpfireteam", 20f, crew: true);
        }

        /// <summary>Each managed fire-fighter gets the burning rooms it knows about (saw, heard, was told, alarm).</summary>
        private static void Reveal()
        {
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.AIController is not HumanAIController ai || !Config.IsManagedBot(c)) { continue; }
                var fires = ai.ObjectiveManager.GetObjective<AIObjectiveExtinguishFires>();
                if (fires == null || ai.ObjectiveManager.IsOrder(fires)) { continue; }
                foreach (var hull in burning)
                {
                    if (!Awareness.Knows(c, Awareness.Kind.Fire, hull) || fires.ReportedTargets.Contains(hull)) { continue; }
                    if (AIObjectiveExtinguishFires.IsValidTarget(hull, c)) { fires.ReportedTargets.Add(hull); }
                }
            }
        }

        /// <summary>
        /// The hands a fire needs. With fire safety: per burning room enough to put it out within
        /// <see cref="FireSafety.Settings.FireTime"/> (one more for someone down in the flames, and the hands added after
        /// the team sprayed without winning: <see cref="FireSafety.ExtraHands"/>), nobody for a room being contained, and
        /// <see cref="Settings.MinTeam"/> only from bots without a damage-control job (two bots no longer both leave the
        /// leaks for a small fire; a single fire's room gets them). Without it: one per room and per 150 px, at least minteam.
        /// </summary>
        private static int Needed(float width, List<Character> pool)
        {
            teams.Clear();
            if (!FireSafety.On) { return Math.Max(Math.Max(burning.Count, 1 + (int)(width / WidthPerHand)), Settings.MinTeam); }
            var stock = FireSafety.Extinguishing();
            float amount = stock.Amount > 0f ? stock.Amount : 60f;
            var bases = new Dictionary<Hull, int>();
            foreach (var hull in burning)
            {
                if (FireSafety.Containing(hull)) { continue; }
                int hands = FireSafety.HandsNeeded(hull.FireSources.Sum(f => f.Size.X), hull.FireSources.Count, hull.OxygenPercentage, amount, FireSafety.Settings.FireTime);
                if (Character.CharacterList.Any(c => c.IsIncapacitated && !c.IsDead && c.CurrentHull == hull && FireSafety.Exposed(c))) { hands++; }
                bases[hull] = hands;
            }
            bool enough = pool.Count(c => assigned.Contains(c) || !Dispatch.HasDuty(c)) >= Settings.MinTeam;
            int needed = 0;
            foreach (var pair in bases)
            {
                teams[pair.Key] = TeamOf(pair.Value, Settings.MinTeam, bases.Count == 1, enough, FireSafety.ExtraHands(pair.Key));
                needed += teams[pair.Key];
            }
            if (needed > 0 && enough) { needed = Math.Max(needed, Settings.MinTeam); }
            return needed;
        }

        /// <summary>
        /// One room's team: its hands, at least <paramref name="minTeam"/> when it is the only fire and there are enough
        /// bots without a damage-control job, then the hands added after spraying without winning on top. Added before
        /// that floor, the first one was swallowed by it (a one-hand fire with minteam 2 stayed at 2 while the log said 3,
        /// 2.18.0 review). Checked by cwp:selftest.
        /// </summary>
        internal static int TeamOf(int hands, int minTeam, bool onlyRoom, bool enough, int extra) =>
            (onlyRoom && enough ? Math.Max(hands, minTeam) : hands) + Math.Max(0, extra);

        /// <summary>
        /// A candidate for the fire team. With fire safety, not the badly hurt while anyone else can go, and only a bot
        /// that may fight at least one of the fires it knows (<see cref="FireSafety.MayFight"/>).
        /// </summary>
        private static bool IsCandidate(Character c, out bool primary)
        {
            if (!Eligible(c, out primary)) { return false; }
            if (!FireSafety.On) { return true; }
            if (Casualty.IsWounded(c) && healthyCandidate) { return false; }
            return burning.Any(h => Awareness.Knows(c, Awareness.Kind.Fire, h) && FireSafety.MayFight(c, h));
        }

        /// <summary>
        /// A managed bot aboard that can work, isn't under a player order nor getting blood for a patient (a medic: the
        /// draw is 59, the fire team 59.4), has fire-fighting in its profile and knows of a fire.
        /// </summary>
        private static bool Eligible(Character c, out bool primary)
        {
            primary = false;
            if (!c.IsBot || !Config.IsManagedBot(c)) { return false; }
            // 2.21.0: the common part through the roster; an extinguisher takes both hands (vanilla 1.15 won't let a one-handed
            // bot fight a fire). 2.22.9 (D1): the roster's verdict alone (2.20.7's old expression is gone).
            if (!Roster.Free(c, TeamNeed, "FireFighting.Eligible")) { return false; }
            if (BloodBank.FetchingFor(c) || c.AIController is not HumanAIController) { return false; }
            // A fire in the station is life-critical: during a departure recall only for a bot already in the station. 2.21.0: not
            // a fire beyond a tethered bot's leash (the reactor warden; vanilla's own fire targets are kept within it too).
            if (!burning.Any(h => Awareness.Knows(c, Awareness.Kind.Fire, h) && HomeScope.MayWorkAt(c, h.Submarine, HomeWork.Fire, lifeCritical: true) &&
                !Roster.TetherBlocks(c, h))) { return false; }
            var entry = Config.GetProfile(c)?.Effective.FirstOrDefault(e => e.Order == ExtinguishFires);
            if (entry == null || !WorldState.Holds(entry.When)) { return false; }
            primary = TaskSpawner.IsActive(entry);
            return true;
        }

        private static bool Carries(Character c) => c.Inventory?.FindItemByTag(Tags.FireExtinguisher, recursive: true) != null;

        /// <summary>The bot is in the same home place as the nearest burning room.</summary>
        private static bool SamePlace(Character c)
        {
            var nearest = burning.OrderBy(h => Math.Abs(h.WorldPosition.X - c.WorldPosition.X) + Math.Abs(h.WorldPosition.Y - c.WorldPosition.Y) * 3f).FirstOrDefault();
            return nearest != null && HomeScope.PlaceOf(nearest.Submarine) == HomeScope.PlaceOf(c.Submarine);
        }

        private static bool IsExtinguishing(Character c) =>
            c.AIController is HumanAIController ai && ai.ObjectiveManager.HasActiveObjective<AIObjectiveExtinguishFire>();

        /// <summary>To the nearest burning room; climbing counts triple.</summary>
        private static float Distance(Character c) => burning.Min(h =>
            Math.Abs(h.WorldPosition.X - c.WorldPosition.X) + Math.Abs(h.WorldPosition.Y - c.WorldPosition.Y) * 3f);

        /// <summary>
        /// Vanilla stows what a bot holds whenever its current objective allows it (idle: HumanAIController.UnequipUnnecessaryItems,
        /// every reaction cycle), and an extinguisher only fits both hands, so it goes into a cabinet. Live run 128: the fire
        /// team stood down at the verdict put theirs away while the engine room burned on. A managed bot on its own sub holding
        /// a working one keeps it while it knows of a fire (only the extinguisher is held back: vanilla still handles suits).
        /// </summary>
        internal static void KeepExtinguisherPrefix(HumanAIController __instance, out List<Item> __state)
        {
            __state = null;
            try
            {
                var c = __instance?.Character;
                // The cheap gates first: vanilla calls this every frame while a bot looks for an item.
                if (c == null || !Config.IsAuthority || !FireSafety.On || !Burning || !Config.IsManagedBot(c)) { return; }
                var held = c.HeldItems.Where(i => i != null && i.UnequipAutomatically && i.HasTag(Tags.FireExtinguisher) && i.Condition > 0f).ToList();
                if (!KeepsExtinguisher(FireSafety.On, Config.IsManagedBot(c) && (Loadout.OnOwnSub(c) || HomeScope.IsAtHome(c)), held.Count > 0, Burning && KnowsFire(c))) { return; }
                foreach (var item in held) { item.UnequipAutomatically = false; }
                __state = held;
            }
            catch (Exception e) { ModLog.Error("UnequipUnnecessaryItems (extinguisher)", e); }
        }

        /// <summary>The held extinguishers may be stowed again (2.22.2 M4: called by DivingGear.UnequipPostfix, also when the original was skipped).</summary>
        internal static void KeepExtinguisherPostfix(List<Item> __state)
        {
            if (__state == null) { return; }
            foreach (var item in __state) { item.UnequipAutomatically = true; }
        }

        /// <summary>The extinguisher in hand isn't stowed: fire safety on, a managed bot on its own sub, holding a working one, a fire it knows of. Checked by cwp:selftest.</summary>
        internal static bool KeepsExtinguisher(bool on, bool managed, bool holds, bool fireKnown) => on && managed && holds && fireKnown;

        /// <summary>
        /// Vanilla grabs the extinguisher nearest the bot, even one the opposite way from the fire. Managed bots weigh
        /// the distance to the fire too, so they take the one on the way.
        /// </summary>
        internal static void ExtinguishActPostfix(AIObjectiveExtinguishFire __instance)
        {
            try
            {
                var get = __instance.getExtinguisherObjective;
                if (get == null || tuned.TryGetValue(get, out _)) { return; }
                tuned.Add(get, Marker);
                var character = __instance.character;
                var hull = __instance.targetHull;
                if (hull == null || !Config.IsAuthority || !Config.IsManagedBot(character) || character.AIController is not HumanAIController ai) { return; }
                Vector2 fire = hull.WorldPosition;
                get.GetItemPriority = i => (ai.UnsafeHulls.Contains(i.CurrentHull) ? 0.1f : 1f) *
                    AIObjective.GetDistanceFactor(i.WorldPosition, fire, factorAtMaxDistance: 0.1f, verticalDistanceMultiplier: 5f, maxDistance: 10000f, factorAtMinDistance: 1f);
            }
            catch (Exception e) { ModLog.Error("ExtinguishFire.Act", e); }
        }
    }
}
