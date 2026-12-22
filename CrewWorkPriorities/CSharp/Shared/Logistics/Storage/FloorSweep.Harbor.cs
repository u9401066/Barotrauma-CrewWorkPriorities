using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.1 (stationtidy, SPEC §7.2): vanilla's cleanup kept from spinning while docked at home, and the station's loose
    /// items found for Harbor's Tidy jobs. The spin, read in the decompiled game (1.15.40): AIObjectiveCleanupItems (a loop)
    /// takes any item of Item.CleanableItems its IsValidTarget passes, also one inside a crate that allows cleanup;
    /// AIObjectiveCleanupItem abandons at once when FindSuitableContainer answers "searched, nothing" (CWP's storage and
    /// ownership prefixes do for what has no home or belongs to the other place), or when a non-ordered cleanup sees its
    /// item still inside a container; the loop then puts it on its ignore list (AIObjectiveLoop.CreateObjectives), and that
    /// list is cleared whenever the loop is selected again (AIObjective.OnSelected → Reset), so the same item is picked
    /// again minutes later, all hour (574 starts in 62 minutes, 2–5 s each). Here every cleanup start is noted (the loop's
    /// ObjectiveConstructor) and every abandonment judged (AIObjective.OnAbandon): ended within 10 s with the item still
    /// where it was and on nobody, twice in a row, and the item is left out of the cleanup for the rest of the stay.
    /// </summary>
    internal static partial class FloorSweep
    {
        /// <summary>An attempt ending this soon after its start, the item unmoved, counts as a spin.</summary>
        private const double SpinWindow = 10.0;
        /// <summary>Two spins in a row (each within this of the last) and the item is left out.</summary>
        private const double SpinChain = 120.0;
        /// <summary>A spun item stays left out this long (the stay is usually shorter; a new stay forgets it).</summary>
        private const double SpinHold = 1800.0;
        /// <summary>Moved less than this (pixels) is "where it was".</summary>
        private const float SpinMove = 60f;

        /// <summary>Where and when a cleanup attempt started.</summary>
        private sealed class Attempt
        {
            /// <summary>Game seconds at the start.</summary>
            public double Started;
            /// <summary>The container it was in (null: loose).</summary>
            public Item Container;
            /// <summary>Its position.</summary>
            public Vector2 At;
        }

        /// <summary>Each live cleanup attempt's start (weak: vanilla drops the objectives).</summary>
        private static readonly ConditionalWeakTable<AIObjectiveCleanupItem, Attempt> attempts = new ConditionalWeakTable<AIObjectiveCleanupItem, Attempt>();
        /// <summary>Per item: spins in a row and when the last one was.</summary>
        private static readonly Dictionary<Item, (int Count, double Last)> spins = new Dictionary<Item, (int, double)>();
        /// <summary>Items left out of vanilla's cleanup, until when.</summary>
        private static readonly Dictionary<Item, double> spinOut = new Dictionary<Item, double>();
        /// <summary>The station's loose items due for tidying (the last scan; Harbor offers them).</summary>
        private static readonly List<Item> stationDue = new List<Item>();
        /// <summary>Docked at home at the last scan (a new stay forgets the spins).</summary>
        private static bool spinJoined;

        /// <summary>The station's loose items due for tidying (floor, settled for &lt;FloorSweep settle&gt;), as of the last scan.</summary>
        internal static IReadOnlyList<Item> StationLoose => stationDue;

        /// <summary>Items left out of vanilla's cleanup this stay for spinning (the smoke check reads it).</summary>
        internal static int SpunOut => spinOut.Count;

        /// <summary>The items left out of vanilla's cleanup for spinning (the smoke check asks the filter about them).</summary>
        internal static IEnumerable<Item> SpunOutItems => spinOut.Where(p => Timing.TotalTime < p.Value).Select(p => p.Key);

        /// <summary>Round start (from Reset).</summary>
        private static void ResetHarbor()
        {
            spins.Clear();
            spinOut.Clear();
            stationDue.Clear();
            crateHome.Clear();
            spinJoined = false;
        }

        /// <summary>
        /// Postfix of AIObjectiveCleanupItems.ObjectiveConstructor (the loop making one attempt): its start, where the item is.
        /// </summary>
        public static void CleanupStartPostfix(Item item, AIObjective __result)
        {
            try
            {
                if (__result is not AIObjectiveCleanupItem attempt || item == null || !Config.Enabled || !Config.IsAuthority) { return; }
                // 2.22.10.2 K3 self-check: the target filter (CleanupTargetPostfix) should have refused it; stopped before it starts.
                if (Kept(item))
                {
                    attempt.Abandon = true;
                    Audit.Note(Audit.Category.Mismatch, Audit.Mechanism.Vanilla, $"keptcleanup|{item.ID}",
                        $"原版的收拾開始拿 {item.Name}（{KeptWords(item)}），清理篩選沒擋到：已停下");
                    return;
                }
                if (!Watching()) { return; }
                attempts.Remove(attempt);
                attempts.Add(attempt, new Attempt { Started = Timing.TotalTime, Container = item.Container, At = item.WorldPosition });
            }
            catch (Exception e) { ModLog.Error("FloorSweep.CleanupStart", e); }
        }

        /// <summary>
        /// Postfix of AIObjective.OnAbandon (every objective; only cleanup attempts are looked at): one that gave up within
        /// <see cref="SpinWindow"/> s with its item unmoved and on nobody is a spin; the second in a row leaves it out.
        /// </summary>
        public static void CleanupAbandonPostfix(AIObjective __instance)
        {
            try
            {
                if (__instance is not AIObjectiveCleanupItem attempt || !attempts.TryGetValue(attempt, out var start)) { return; }
                attempts.Remove(attempt);
                var item = attempt.item;
                double now = Timing.TotalTime;
                if (item == null || item.Removed || !Watching() || now - start.Started > SpinWindow) { return; }
                if (item.GetRootInventoryOwner() is Character || item.Container != start.Container || Vector2.Distance(item.WorldPosition, start.At) > SpinMove) { return; }
                int count = spins.TryGetValue(item, out var s) && now - s.Last < SpinChain ? s.Count + 1 : 1;
                if (spins.Count > 1024) { spins.Clear(); }
                spins[item] = (count, now);
                if (count < 2 || spinOut.ContainsKey(item)) { return; }
                spinOut[item] = now + SpinHold;
                Log.Line($"[CWP 哨站] 原版的收拾一直拿 {item.Name}（{HomeScope.PlaceName(HomeScope.PlaceOf(item.Submarine))} {Storage.HullName(item.CurrentHull)}）" +
                    $"又馬上放棄（{count} 次）：這次停靠不再收它", Color.LightGray);
            }
            catch (Exception e) { ModLog.Error("FloorSweep.CleanupAbandon", e); }
        }

        /// <summary>Docked at home: the spin is watched and filtered.</summary>
        private static bool Watching() => HomeScope.Joined;

        /// <summary>
        /// The cleanup filter's 2.22.1 part (CleanupTargetPostfix, while docked at home with &lt;HomeFixes stationtidy&gt;):
        /// an item that spun twice, or one the take gate refuses (a player's), is no cleanup target for our crew.
        /// </summary>
        internal static bool HarborRefuses(Item item, Character character)
        {
            if (item == null || character == null || !character.OnOurTeam() || !Watching()) { return false; }
            if (spinOut.TryGetValue(item, out double until) && Timing.TotalTime < until) { return true; }
            if (CleanupCrateHome(item, character)) { return true; }
            return !TakeGate.May(item, character, Audit.Mechanism.Harbor);
        }

        /// <summary>Per item in a cleanup crate: whether its home answer was that crate (or none), and until when the answer holds.</summary>
        private static readonly Dictionary<Item, (bool Refuse, double Until)> crateHome = new Dictionary<Item, (bool, double)>();

        /// <summary>
        /// 2.22.7 (12-18, S7-7, &lt;HomeFixes cleanupcrates&gt;): an item in a crate vanilla's cleanup empties (allowcleanup) whose
        /// home answer is that crate or none is refused at the first attempt, not after two spins (the answer is asked once a
        /// minute per item: the filter runs for every cleanup candidate).
        /// </summary>
        private static bool CleanupCrateHome(Item item, Character character)
        {
            if (!Fixes.CleanupCrates.On || item.Container is not Item crate || !crate.HasTag(Tags.AllowCleanup)) { return false; }
            double now = Timing.TotalTime;
            if (crateHome.TryGetValue(item, out var known) && now < known.Until) { return known.Refuse; }
            var home = Storage.HomeFor(item, character);
            bool refuse = home == null || home.Item == crate;
            if (crateHome.Count > 1024) { crateHome.Clear(); }
            crateHome[item] = (refuse, now + 60.0);
            return refuse;
        }

        /// <summary>From the scan: a new stay forgets the spins; the station's loose items while docked (stationtidy on).</summary>
        private static void ScanHarbor(double now)
        {
            bool joined = HomeScope.Joined;
            if (joined != spinJoined)
            {
                spins.Clear();
                spinOut.Clear();
            }
            spinJoined = joined;
            if (spinOut.Count > 0) { foreach (var gone in spinOut.Where(p => p.Key.Removed || now >= p.Value).Select(p => p.Key).ToList()) { spinOut.Remove(gone); } }
        }

        /// <summary>One loose station item found by the scan: due once it has lain there for &lt;FloorSweep settle&gt;.</summary>
        private static void NoteStationLoose(Item item, double now, HashSet<Item> seen)
        {
            seen.Add(item);
            if (!looseSince.TryGetValue(item, out double since))
            {
                looseSince[item] = now;
                return;
            }
            if (now - since >= Settings.Settle) { stationDue.Add(item); }
        }
    }
}
