// 2.22.7 (K3, SPEC-2.22.7 §3.9 "Jobs", S1-S4, D-7.24): the wreck and ruin salvage jobs. Kind Job, Sub = ErrandSource.WreckSalvage
// (30), Rest layer (points = the Upkeep class value + the items' value; Prevented = the ledger gaps they close, S4). One job is
// one bundle (WreckSalvage.Bundles.cs) on one site; at most <salvagehands> live on a site and <salvagetime> bot-seconds per site
// (SalvageSites). The executor: a dry single small item inside → AIObjectiveStockMove { Away }; else the salvage haul
// (Haul.ForSalvage: suits up, carries across water, stows at home once inside and dry). Both are registered as trips at
// <see cref="TripPriority"/> (an actuated StockMove reports its own Priority field, 0, so unregistered it never outranked Idle).
// The route never crosses an outpost, a station, a friendly or another vessel's room (only our subs' and the site's).
// Ref R80: HumanAIController.cs UnequipUnnecessaryItems :682-710 (the heavy-suit abandon while a MoveItem targets one on a path
// that needs gear): the haul has no MoveItem while out, its stow's MoveItem runs aboard. Idea only.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using static CrewWorkPriorities.Risk;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (§3.9): salvage of the wrecks and ruins SalvageSites allows (publish, appraise, act, end).</summary>
    internal static partial class WreckSalvage
    {
        /// <summary>Wreck and ruin salvage: &lt;IncidentFixes salvagewrecks&gt; (default off) and the board jobs.</summary>
        internal static bool SitesOn => Fixes.IncidentSalvageWrecks.On && BoardJobs.On;

        /// <summary>
        /// A salvage trip's priority: ordinary upkeep (the surgery table's prep 20, Empties 16), below the ammo keeper (30), every
        /// duty band (Bands, 59+) and orders; damage control defers it (a Stow trip).
        /// </summary>
        internal const float TripPriority = 20f;

        /// <summary>One live site run: its site, bundle, executor and objective.</summary>
        private sealed class SiteRun
        {
            /// <summary>The wreck or ruin the run takes from.</summary>
            public Submarine Site;
            /// <summary>The bundle granted (the lead first).</summary>
            public List<Item> Items;
            /// <summary>The bundle's lead item (the job's key).</summary>
            public Item Lead;
            /// <summary>The objective that carries it (the haul executor or a stock move).</summary>
            public AIObjective Objective;
            /// <summary>Carried by the haul executor (else a direct stock move).</summary>
            public bool Hauled;
            /// <summary>Where it is put away aboard (null: storage's own choice).</summary>
            public ItemContainer Home;
        }

        /// <summary>
        /// 2.22.7 recheck 4 (r4a-1): bots kept off a site after a haul stopped aboard for air, by (bot, site) ID: until when, and
        /// the words (every bundle of the site, not only the one whose run stopped).
        /// </summary>
        private static readonly Dictionary<(int Bot, int Site), (double Until, string Why)> airRest = new Dictionary<(int, int), (double, string)>();
        /// <summary>The live site runs by lease.</summary>
        private static readonly Dictionary<BoardLease, SiteRun> siteRuns = new Dictionary<BoardLease, SiteRun>();
        /// <summary>Scratch: a site's candidates, best first.</summary>
        private static readonly List<Item> siteFound = new List<Item>();
        /// <summary>Scratch: the items in live runs (never offered twice).</summary>
        private static readonly HashSet<Item> busy = new HashSet<Item>();
        /// <summary>Scratch: a bundle being built, and its fitted part at a grant.</summary>
        private static readonly List<Item> bundle = new List<Item>(), fitted = new List<Item>();
        /// <summary>Items brought home from the sites this round (the round line's 帶回).</summary>
        internal static int SiteBrought { get; private set; }
        private static readonly Perf.Slot sitePerf = Perf.Own("拾回");

        /// <summary>Live salvagers (site runs) on <paramref name="site"/>.</summary>
        internal static int HandsOn(Submarine site)
        {
            int n = 0;
            foreach (var pair in siteRuns)
            {
                if (pair.Value.Site == site && pair.Key.Live) { n++; }
            }
            return n;
        }

        /// <summary>A live salvager of <paramref name="site"/> (the salvage.stop speaker; null: none).</summary>
        internal static Character SalvagerOn(Submarine site)
        {
            foreach (var pair in siteRuns)
            {
                if (pair.Value.Site == site && pair.Key.Live && pair.Key.Bot is Character bot && !bot.IsDead) { return bot; }
            }
            return null;
        }

        /// <summary>Once a second (from Publish): each salvageable site's bundles as jobs, within its hands.</summary>
        private static void PublishSites(double now)
        {
            StepAfter(now);
            siteOffers.Trim(now);
            if (!SitesOn || SalvageSites.All.Count == 0) { return; }
            long started = Perf.Begin();
            busy.Clear();
            foreach (var pair in siteRuns)
            {
                if (!pair.Key.Live) { continue; }
                foreach (var item in pair.Value.Items) { busy.Add(item); }
            }
            var sites = SalvageSites.All;
            for (int s = 0; s < sites.Count; s++)
            {
                var site = sites[s];
                if (!SalvageSites.Salvageable(site.Sub, out string why))
                {
                    SalvageSites.Note(site, why, null);
                    if (site.BotSeconds >= Fixes.SalvageTime.Value) { SalvageSites.Finished(site, budget: true); }
                    continue;
                }
                // 2.22.7 review (salvage-9): no scan while every hand of the site is on a run (it would only feed the note).
                int hands = (int)Fixes.SalvageHands.Value - HandsOn(site.Sub);
                if (hands <= 0) { continue; }
                ScanSite(site.Sub, siteFound, now);
                if (siteFound.Count == 0)
                {
                    SalvageSites.Note(site, "沒有可拾回的東西", null);
                    if (HandsOn(site.Sub) == 0) { SalvageSites.Finished(site, budget: false); }
                    continue;
                }
                SalvageSites.Note(site, null, siteFound);
                int free = hands;
                for (int i = 0; i < siteFound.Count && free > 0; i++)
                {
                    var lead = siteFound[i];
                    if (busy.Contains(lead) || !AnyoneCanTake(lead, now)) { continue; }
                    Bundle(lead, siteFound, busy, bundle);
                    foreach (var item in bundle) { busy.Add(item); }
                    // 2.22.7 recheck 2 (r2b-3): the cached job takes the bundle over in place (WreckSalvage.Offers.cs).
                    OfferSite(site.Sub, bundle);
                    free--;
                }
            }
            Perf.End(sitePerf, started);
        }

        /// <summary>
        /// One bot's cell: from our sub (the bot on this run keeps its cell), the lead not ignored by it, a home on our subs, room
        /// for the lead, a finite route there that crosses no outpost, station, friendly or other vessel's room, and the route's
        /// risk within the property cap (Risk.WithinCap Upkeep). Seconds: there and back, and the work.
        /// </summary>
        private static Appraisal AppraiseSite(Character bot, Submarine site, List<Item> items)
        {
            var lead = items[0];
            if (OnSiteRun(bot, lead)) { return new Appraisal(0f, true, 0f, default, 0f, 0f, pickup: lead.ID); }
            if (!WorldState.IsCrewSub(bot.Submarine)) { return Appraisal.Blocked("不在我們船上"); }
            if (airRest.TryGetValue((bot.ID, site.ID), out var rest) && Timing.TotalTime >= rest.Until) { airRest.Remove((bot.ID, site.ID)); }
            else if (rest.Why != null) { return Appraisal.Blocked(rest.Why); }
            if (lead.IgnoreByAI(bot)) { return Appraisal.Blocked("原版不讓拿"); }
            var hull = HullOf(lead);
            if (hull == null) { return Appraisal.Blocked("不在船艙裡"); }
            if (HomeOf(lead, bot) == null) { return Appraisal.Blocked("船上沒地方放"); }
            if (!SiteFits(bot, lead)) { return Appraisal.Blocked("身上放不下"); }
            var route = PathCache.Find(bot, hull.ID, true, out float leg, out float speed);
            float there = PathCache.Seconds(route, leg, speed);
            if (float.IsNaN(there) || float.IsInfinity(there)) { return Appraisal.Blocked("沒有確定的路線"); }
            if (route != null && Foreign(route, site) is string foreign) { return Appraisal.Blocked($"路線經過{foreign}"); }
            // 2.22.7 review (salvage-1): a worn suit's tank under Haul.SalvageAirLeave never sets out (it would run dry in the water);
            // 2.22.8: unless a full tank is at hand, which the haul swaps in before it leaves (WreckSalvage.Return.cs).
            if (DivingGear.WornDivingGear(bot, out float air) != null && air < Haul.SalvageAirLeave && !TankAtHand(bot)) { return Appraisal.Blocked($"潛水裝氧氣只剩 {air:0}%"); }
            // 2.22.7 review (salvage-2): a way through the water is appraised as the haul makes it (suited before the exit:
            // HazardMap.AppraiseOutside, the walk to the last room of ours on the route, then the swim); a site docked to us by
            // its own rooms (no outside part) as a walk.
            bool water = route == null || route.Unreachable || route.Outside > 0f;
            string hard = null;
            var parts = water ? HazardMap.AppraiseOutside(bot, ExitOf(route), hull.WorldPosition, Weights.Default.DefaultWork, out hard)
                : HazardMap.Route(bot, hull.ID, Weights.Default.DefaultWork);
            if (hard != null) { return Appraisal.Blocked(hard); }
            float risk = Combine(parts);
            if (!Risk.WithinCap(WorkClass.Upkeep, risk, 0f, Weights.Default, out string why)) { return Appraisal.Blocked(why ?? "太危險"); }
            return new Appraisal(there * 2f + Weights.Default.DefaultWork, true, risk, parts, 0f, 0f, pickup: lead.ID);
        }

        /// <summary>The last room of our subs on the route (the exit the swim starts from; 0: none known).</summary>
        private static int ExitOf(PathCache.Route route)
        {
            if (route == null) { return 0; }
            int exit = 0;
            foreach (int id in route.Hulls)
            {
                if (Leases.HullOf(id) is Hull h && WorldState.IsCrewSub(h.Submarine)) { exit = id; }
            }
            return exit;
        }

        /// <summary>The first room on the route that is neither our subs' nor the site's, in words (null: none; §3.9 "Do not").</summary>
        private static string Foreign(PathCache.Route route, Submarine site)
        {
            foreach (int id in route.Hulls)
            {
                if (Leases.HullOf(id) is not Hull h || h.Submarine == site || WorldState.IsCrewSub(h.Submarine)) { continue; }
                return Sides.Words(Sides.PlaceOf(h.Submarine));
            }
            return null;
        }

        /// <summary>
        /// The grant: the part of the bundle this bot takes (FitBundle), its home, the executor (D-7.24): a dry single small item
        /// inside → StockMove { Away }; else the salvage haul. Registered as a trip (TripPriority, Stow). Null: nothing to do now.
        /// </summary>
        private static Actuation ActSite(BoardLease lease, Submarine site, List<Item> items)
        {
            var bot = lease?.Bot;
            if (bot?.AIController is not HumanAIController ai || !SitesOn) { return null; }
            double now = Timing.TotalTime;
            if (!SalvageSites.Salvageable(site, out _)) { return null; }
            fitted.Clear();
            foreach (var item in items)
            {
                if (item != null && !item.Removed && EligibleAt(item, site, now)) { fitted.Add(item); }
            }
            var load = new List<Item>();
            FitBundle(bot, fitted, load);
            // More than one big item cannot go in one trip's hands; the fitted part keeps one (Bundles.FitBundle).
            if (Big(load) > 1) { return null; }
            if (load.Count == 0) { return null; }
            var lead = load[0];
            var home = HomeOf(lead, bot);
            var hull = HullOf(lead);
            if (home == null || hull == null) { return null; }
            var manager = ai.ObjectiveManager;
            bool heavy = AnyHeavy(load);
            bool dry = !WetWay(bot, hull);
            AIObjective objective = null;
            bool hauled = false;
            if (load.Count == 1 && !heavy && dry)
            {
                objective = new AIObjectiveStockMove(bot, manager, lead, home) { Away = true, CanTake = it => Fits(bot, it) };
            }
            else
            {
                objective = Haul.ForSalvage(bot, load, home);
                hauled = objective != null;
            }
            if (objective == null) { return null; }
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Stow, $"拾回：{lead.Name}", TripPriority, Cond.None));
            if (!manager.Objectives.Contains(objective)) { return null; }
            lease.Pickup = lead.ID;
            var run = new SiteRun { Site = site, Items = load, Lead = lead, Objective = objective, Hauled = hauled, Home = home };
            siteRuns[lease] = run;
            var sitRec = SalvageSites.Of(site);
            Log.Key(LogArea.Logistics, $"[CWP 拾回] {bot.Name} 去{SalvageSites.Kind(Sides.PlaceOf(site))} {SalvageSites.NameOf(site)} 拾回：{Tally(load)}" +
                $"（{(hauled ? $"搬運{(heavy ? "，重潛水衣用手拿" : "")}{(dry ? "" : "，走水路先穿潛水衣")}" : "直接搬")}；收進 {home.Item.Name}）");
            if (sitRec != null && !sitRec.GoSaid)
            {
                sitRec.GoSaid = true;
                Speech.Say(bot, Talk.Chatter, Topic.Work, Lines.Get("salvage.go", "我去[site]把有用的東西搬回來。", ("site", SalvageSites.SpokenName(site))), $"cwpsalvagego{site.ID}", 60f);
            }
            return new Actuation
            {
                Label = CleanupItemsId,
                Make = (l, m) => objective,
                Measure = l => Progress(l.Bot, run),
                Done = l => objective.IsCompleted || AllHome(run, l.Bot),
                // 2.22.7 recheck 2 (r2a-2): a haul stopped aboard for air ends revoked, not done (AIObjectiveHaul.SalvageAirOut).
                // 2.22.8: a hostile with items on the carrier turns the haul home instead (WreckSalvage.SiteAbort).
                Abort = l => SiteAbort(l, site, objective),
                StallAfter = Weights.Default.DefaultWork * 6f,
            };
        }

        /// <summary>Progress of a run: items home count a full step each, then the way to the next one or home.</summary>
        private static float Progress(Character bot, SiteRun run)
        {
            int home = 0;
            Item next = null;
            foreach (var item in run.Items)
            {
                if (Brought(item, bot)) { home++; }
                else if (next == null && !item.IsOwnedBy(bot)) { next = item; }
            }
            float way = next != null ? Vector2.Distance(bot.WorldPosition, next.WorldPosition) : Vector2.Distance(bot.WorldPosition, run.Home.Item.WorldPosition);
            return home * Carried - way / Percent;
        }

        /// <summary>The item is on our subs and no longer on this bot (put away, or put down in a dry room).</summary>
        private static bool Brought(Item item, Character bot) => !item.Removed && WorldState.IsCrewSub(item.Submarine) && !item.IsOwnedBy(bot);

        /// <summary>Every item of the run is brought (or gone).</summary>
        private static bool AllHome(SiteRun run, Character bot)
        {
            foreach (var item in run.Items)
            {
                if (!item.Removed && !Brought(item, bot)) { return false; }
            }
            return true;
        }

        /// <summary><paramref name="bot"/> holds a live site run whose bundle has <paramref name="lead"/>.</summary>
        private static bool OnSiteRun(Character bot, Item lead)
        {
            foreach (var pair in siteRuns)
            {
                if (pair.Key.Bot == bot && pair.Key.Live && pair.Value.Items.Contains(lead)) { return true; }
            }
            return false;
        }

        /// <summary>A site run ended: what it brought (counted per site, the line), or why it stopped (a hostile: the failure memory).</summary>
        private static void SiteEnded(BoardLease lease, LeaseEnd end, string why)
        {
            if (!siteRuns.TryGetValue(lease, out var run)) { return; }
            siteRuns.Remove(lease);
            var bot = lease.Bot;
            if (bot == null) { return; }
            var site = SalvageSites.Of(run.Site);
            // 2.22.7 review (salvage-7): what is still on the carrier is followed and counted once aboard (WreckSalvage.Aftercare).
            int n = CountRun(run.Items, bot, site, Timing.TotalTime);
            if (site != null && n > 0) { site.LastHand = bot; }
            string where = $"{SalvageSites.Kind(Sides.PlaceOf(run.Site))} {SalvageSites.NameOf(run.Site)}";
            if (n > 0) { Log.Key(LogArea.Logistics, $"[CWP 拾回] {bot.Name} 從{where} 帶回 {n}/{run.Items.Count} 件{(n < run.Items.Count && !string.IsNullOrEmpty(why) ? $"（其餘：{why}）" : "")}"); }
            else { Log.Key(LogArea.Logistics, $"[CWP 拾回] {bot.Name} 在{where} 沒帶回東西（{(string.IsNullOrEmpty(why) ? end.ToString() : why)}）"); }
            if (SalvageSites.HostileNow(run.Site))
            {
                FailMemory.Note(bot, lease.Key, EndCause.SiteHostile, Timing.TotalTime, EndCauses.Words(EndCause.SiteHostile));
            }
            // 2.22.7 recheck 3 (r3a-4): stopped aboard for air (a suit taken with a half-empty tank): the revoke leaves no hold,
            // so this bot is kept off the site for AirRest (a powered locker refills the tank meanwhile) instead of a grant loop.
            // Recheck 4 (r4a-1): per site (airRest, every bundle of it), the board's own hold on this key kept as well.
            else if ((run.Objective as AIObjectiveHaul)?.SalvageAirOut is string air)
            {
                FailMemory.Note(bot, lease.Key, EndCause.Refused, Timing.TotalTime, air, AirRest);
                if (run.Site != null) { airRest[(bot.ID, run.Site.ID)] = (Timing.TotalTime + AirRest, air); }
            }
        }

        /// <summary>2.22.7 recheck 3 (r3a-4): how long a bot whose haul stopped aboard for air is kept off that site (s).</summary>
        private const float AirRest = 120f;

        /// <summary>
        /// 2.22.7 self-check 拾回 (a), (d) over the live site runs: no item off a wreck or ruin, on a player's, crew or friendly body,
        /// illegitimate; no heavy-suit carrier with a MoveItem while out of our subs.
        /// </summary>
        internal static void CheckSiteRuns(Action<string, bool, string> check)
        {
            foreach (var pair in siteRuns)
            {
                var lease = pair.Key;
                var run = pair.Value;
                if (!lease.Live || lease.Bot is not Character bot) { continue; }
                foreach (var item in run.Items)
                {
                    if (item == null || item.Removed || WorldState.IsCrewSub(item.Submarine) || item.IsOwnedBy(bot)) { continue; }
                    var place = Sides.PlaceOf(item.Submarine);
                    var owner = item.GetRootInventoryOwner() as Character;
                    // 2.22.7 review (salvage-6): what the run no longer takes (a living one or a crewmate has it, it lies in the
                    // open water) is not the run's target: the haul dropped it (SalvageGone).
                    if ((owner != null && (!owner.IsDead || Sides.IsCrew(owner))) || item.Submarine == null) { continue; }
                    bool ok = place is Place.Wreck or Place.Ruin && !item.Illegitimate && (owner == null ||
                        (owner.IsDead && !SalvageSites.Played(owner) && !Sides.IsCrew(owner) && owner.TeamID != CharacterTeamType.FriendlyNPC));
                    check($"拾回目標不在友方、中立、前哨站、玩家身上：{item.Name}", ok, $"{Sides.Words(place)}{(owner != null ? $"，在 {owner.Name} 身上" : "")}{(item.Illegitimate ? "，贓物" : "")}");
                }
                if (bot.CurrentHull != null && WorldState.IsCrewSub(bot.Submarine)) { continue; }
                bool carriesSuit = false;
                foreach (var item in run.Items) { carriesSuit |= item.HasTag(Tags.HeavyDivingGear) && item.IsOwnedBy(bot); }
                if (!carriesSuit || (bot.AIController as HumanAIController)?.ObjectiveManager is not AIObjectiveManager manager) { continue; }
                bool moving = false;
                foreach (var o in manager.Objectives) { moving |= o is AIObjectiveMoveItem; }
                check($"拾回：{bot.Name} 拿著重潛水衣在船外時沒有搬物目標（原版會放棄）", !moving, SalvageSites.NameOf(run.Site));
            }
        }

        /// <summary>Self-check 拾回 (c): every live site run is on a site a crew character has stood in this round.</summary>
        internal static void CheckSitesVisited(Action<string, bool, string> check)
        {
            foreach (var pair in siteRuns)
            {
                if (!pair.Key.Live) { continue; }
                check($"拾回地點有人進去過：{SalvageSites.NameOf(pair.Value.Site)}", SalvageSites.Visited(pair.Value.Site), pair.Key.Bot?.Name ?? "");
            }
        }

        /// <summary>A live site run is on <paramref name="site"/> (self-check 拾回 (b), (c)).</summary>
        internal static bool AnyRunOn(Submarine site) => HandsOn(site) > 0;

        /// <summary>Round start (from ResetJobs).</summary>
        private static void ResetSites()
        {
            siteRuns.Clear();
            airRest.Clear();
            siteFound.Clear();
            busy.Clear();
            bundle.Clear();
            fitted.Clear();
            stacks.Clear();
            valueOf.Clear();
            afters.Clear();
            siteOffers.Clear();
            itemOffers.Clear();
            SiteBrought = 0;
            ResetReturn();
        }
    }
}
