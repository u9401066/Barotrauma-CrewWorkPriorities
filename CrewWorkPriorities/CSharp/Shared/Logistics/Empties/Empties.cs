using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 空罐回收 (2.20.7, empties as a daily routine). Spent things (an empty oxygen tank or battery cell, a used-up fuel rod,
    /// an empty welding fuel tank, any mod's item with a recycle recipe) had many sources and no way out: the swap jobs kept
    /// them in a pocket when no shelf had room, tidying tried again every ten minutes, the rod cabinet filled up (2.20.5: 263
    /// failed put-aways, spent rods 27 → 41, pockets full for over an hour, 93 of the station's 151 tanks empty). Here every
    /// spent thing has one exit (<see cref="Stow"/>): a working shelf or dock of its place, the other place's when its own
    /// has none (the dock crossed for refilling only, brought back full), a recycle batch at the fabricator with the
    /// vanilla recipe, the deconstructor (&lt;Empties scrap&gt;: 2.21.0 "safe" by default, Empties.Safe.cs), or the place's empties bin; and in peace, once after
    /// docking and every &lt;Empties interval&gt;, one bot at a time collects them from pockets, floors and cabinets.
    /// </summary>
    internal static partial class Empties
    {
        internal static Module Register() => new Module("空罐回收")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Empties", Settings.Load) }
        };

        private const double UpdateInterval = 1.0;
        /// <summary>The first round of the routine this long after the round starts or the sub docks.</summary>
        private const double FirstRun = 45.0;
        private const double StepInterval = 2.0;
        private const double SkipTime = 600.0;

        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref double nextRun => ref Mine.nextRun;
        private static ref double nextStep => ref Mine.nextStep;
        private static ref bool wasDocked => ref Mine.wasDocked;
        private static Dictionary<Item, double> skip => Mine.skip;
        private static Dictionary<Item, double> noted => Mine.noted;
        private static ref int stowed => ref Mine.stowed;
        private static ref int refilled => ref Mine.refilled;
        private static ref int crossed => ref Mine.crossed;
        private static ref int broughtBack => ref Mine.broughtBack;
        private static ref int recycledItems => ref Mine.recycledItems;
        private static ref int scrapped => ref Mine.scrapped;
        private static ref int binned => ref Mine.binned;
        private static ref int failures => ref Mine.failures;

        public static void Reset()
        {
            nextUpdate = nextStep = 0;
            nextRun = GameClock.Now + FirstRun;
            wasDocked = false;
            skip.Clear();
            noted.Clear();
            stowed = refilled = crossed = broughtBack = recycledItems = scrapped = binned = failures = 0;
            ResetTrips();
            ResetJobs();
            ResetPass();
            ResetSurvey();
            ResetBins();
            ResetRecycle();
            ResetBack();
            ResetSafe();
            refillerSeen.Clear();
        }

        /// <summary>
        /// Takes over a spent or empty item the bot holds (refill, recycle, scrap, the bin, else its own cabinet) with a trip
        /// of its own, started now. False: not an empty (<see cref="Classify"/> keeps it), a trip with it failed less than
        /// 10 minutes ago (<see cref="Waiting"/>), not in peace, the bot isn't free for it or nowhere to go (the reason is
        /// logged); the caller then does what it did before (tidying its own cabinet, the swap's StoreItem).
        /// </summary>
        internal static bool Stow(Character bot, Item item)
        {
            try
            {
                if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority || bot == null || item == null || item.Removed) { return false; }
                if (item.GetRootInventoryOwner() != bot || !bot.IsBot || !Config.IsManagedBot(bot)) { return false; }
                if (TripOf(bot) is Trip under) { return under.Item == item; }
                // A failed trip waits its 10 minutes here too (tidying hands the same item over again every couple of minutes).
                if (Skipped(item, GameClock.Now)) { return false; }
                var kind = Classify(item);
                if (kind == EmptyKind.Keep || !Peace() || !WorldState.IsAvailable(bot) || bot.CurrentHull == null || !HomeScope.IsAtHome(bot)) { return false; }
                if (bot.AIController is not HumanAIController) { return false; }
                var plan = PlanFor(item, bot, Source.Pocket, kind);
                NoteNoScrap(item, kind, plan);
                if (plan.Exit == Exit.None)
                {
                    Note(item, $"[CWP 回收] {bot.Name} 身上的 {Label(item)} 沒有去處（{plan.Why}）", Color.Orange);
                    return false;
                }
                if (GateRefuses(bot, plan) is string gate)
                {
                    Note(item, $"[CWP 回收] {bot.Name} 身上的 {Label(item)} 要去哨站，現在不行（{gate}）", Color.Orange);
                    return false;
                }
                if (!StartTrip(bot, item, plan, Source.Pocket, routine: false)) { return false; }
                stowed++;
                return true;
            }
            catch (Exception e)
            {
                ModLog.Error("Empties.Stow", e);
                return false;
            }
        }

        /// <summary>The item sits on a working refiller (perhaps the other side's) and is not full yet: leave it there.</summary>
        internal static bool Refilling(Item item)
        {
            if (item == null || item.Removed || !Storage.IsRefillable(item, out bool battery) || item.ConditionPercentage >= Storage.RefillBelow) { return false; }
            var shelf = item.Container;
            return shelf != null && Storage.IsRefillerKind(shelf, battery) && Storage.RefillerWorks(shelf);
        }

        /// <summary>
        /// A tank or cell of one home place that was taken to the other place's shelf to be refilled and is full now
        /// (≥ <see cref="Storage.RefillBelow"/>): due to go back. The routine brings it back itself (the carry-back leaves
        /// things on powered shelves alone); a carry-back that sees it may take it too.
        /// </summary>
        internal static bool RefilledAway(Item item)
        {
            if (item == null || item.Removed || HomeScope.Station == null || !Storage.IsRefillable(item, out bool battery)) { return false; }
            var shelf = item.Container;
            if (shelf == null || !Storage.IsRefillerKind(shelf, battery) || item.ConditionPercentage < Storage.RefillBelow) { return false; }
            return Away(item, shelf);
        }

        /// <summary>The item lies (or would lie) in <paramref name="shelf"/> in the other home place than its own.</summary>
        private static bool Away(Item item, Item shelf)
        {
            var origin = HomeScope.Origin(item, quiet: true);
            var place = HomeScope.PlaceOf(shelf.Submarine);
            return origin != HomePlace.Away && place != HomePlace.Away && origin != place;
        }

        /// <summary>An empty waiting in its place's empties bin (storage's gathering should leave it there).</summary>
        internal static bool InBin(Item item) => item?.Container != null && item.Container.HasTag(BinTag) && Classify(item) != EmptyKind.Keep;

        /// <summary>This bot's empties trip takes it into our station (one of the station's workers, like the carry-back).</summary>
        internal static bool OnStationJob(Character c) =>
            c != null && HomeScope.Station != null && (BulkHaul.OnStationJob(c) || (TripOf(c) is Trip t &&
            (t.Item?.Submarine == HomeScope.Station || t.Target?.Submarine == HomeScope.Station)));

        /// <summary>
        /// The trip would take a bot from the sub into our station (its target or machine is there) and the station gate
        /// doesn't let it go now: why (null: it may, or the trip stays on the bot's side).
        /// </summary>
        private static string GateRefuses(Character bot, Plan plan)
        {
            var station = HomeScope.Station;
            var target = plan.To?.Item ?? plan.Batch?.Fab.Item;
            if (station == null || target?.Submarine != station || HomeScope.InStation(bot)) { return null; }
            return HomeScope.WhyNotAt(bot, station, HomeWork.Upkeep, false, quiet: true);
        }

        private static bool Peace() => WorldState.Holds(Cond.Peace) && !DamageControl.Active && !WorldState.Boarded && !WorldState.InCombat;

        private static string Label(Item item) => $"{item.Name}（{item.ConditionPercentage:0}%）";

        /// <summary>A line about one item at most every 10 minutes.</summary>
        private static void Note(Item item, string text, Color color)
        {
            double now = GameClock.Now;
            if (noted.TryGetValue(item, out double at) && now - at < SkipTime) { return; }
            if (noted.Count > 256) { noted.Clear(); }
            noted[item] = now;
            Log.Line(text, color);
        }

        private static bool Skipped(Item item, double now) => skip.TryGetValue(item, out double until) && now < until;

        /// <summary>The item waits after a trip with it failed (the routine and <see cref="Stow"/> leave it out for now; for the smoke check).</summary>
        internal static bool Waiting(Item item) => item != null && Skipped(item, GameClock.Now);

        /// <summary>Once a second (from the per-bot hook): trips settled, batches watched, and in peace the routine's next step.</summary>
        private static void Update()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextUpdate, now, UpdateInterval)) { return; }
            try
            {
                WatchBatches(now);
                // Docked just now: a round soon (the voyage's empties, and the station's).
                bool docked = WorldState.Docked;
                if (docked && !wasDocked) { nextRun = Math.Min(nextRun, now + FirstRun); }
                wasDocked = docked;
                if (!Peace() || now < nextStep) { return; }
                nextStep = now + StepInterval;
                if (routineTrip != null || RoutineWaiting(now)) { return; }
                if (CollectMade(now)) { return; }
                // 2.21.0 g5: between rounds, a tank or cell lent to the other place's shelf goes back once it is full.
                if (pass == null && BackOne(now)) { return; }
                if (pass == null)
                {
                    if (now < nextRun) { return; } // R20 hold: the rest after a finished pass (set when the pass ends)
                    // 2.22.4 (K1, §3.6): with the frame driver running the survey is a spread job; the pass starts once it is done.
                    if (!SurveyReady(now)) { return; }
                    StartPass(now);
                }
                Step(now);
            }
            catch (Exception e) { ModLog.Error("Empties.Update", e); }
        }

        /// <summary>cwp_status: the routine and what it did this round.</summary>
        public static string Summary()
        {
            if (!Settings.Enabled) { return "空罐回收：關閉"; }
            string bins = string.Join("、", chosenBins.Where(p => p.Value != null && !p.Value.Removed).Select(p => $"{HomeScope.PlaceName(p.Key)} {p.Value.Name}#{p.Value.ID}"));
            return $"空罐回收：交給回收 {stowed} 次、送去充 {refilled}、跨處充氣 {crossed}、充好帶回 {broughtBack}、合成機回收 {recycledItems} 件、拆 {scrapped}（scrap={Settings.Scrap}）、放進空罐箱 {binned}、沒完成 {failures}" +
                $"｜空罐箱：{(bins.Length > 0 ? bins : "還沒選")}" +
                (pass != null ? $"｜日常進行中（第 {passes} 輪，剩 {pass.Queue.Count} 件）" : $"｜下一輪約 {Math.Max(0, nextRun - GameClock.Now) / 60:0} 分鐘後") +
                (tripJobs.Count > 0 ? $"｜進行中：{string.Join("、", tripJobs.Select(j => j.Job.State).OfType<Trip>().Select(t => $"{t.Bot.Name} {t.What}"))}" : "");
        }
    }
}
