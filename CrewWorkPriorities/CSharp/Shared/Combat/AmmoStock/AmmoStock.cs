using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Turret ammo stock in peace (our main sub's turret loaders that take ammo boxes).
    /// Vanilla bots only refill a loader whose box is completely empty, and the combat runner swaps out boxes below
    /// lowammo %, so leftovers pile up on the shelves (a box at 20 % is never used again) and spent boxes lie on the
    /// floor (an empty box has no preferred container, vanilla cleanup never picks it up). Here one free bot at a time:
    /// tops up a loaded box from a leftover of the same kind (vanilla's "combine": the box in the loader gains what
    /// the leftover had), swaps a spent loaded box for a full one, merges leftovers on the shelves into full boxes,
    /// recycles empty boxes at the fabricator (the "recycle" recipe: an empty box plus a little material, far cheaper
    /// than a new box) while the spare stock is below the reserve, puts empty boxes lying around onto a shelf, and
    /// scraps empty supply crates at the deconstructor. Shortages are logged and radioed when docked at an outpost.
    /// </summary>
    internal static partial class AmmoStock
    {
        internal static Module Register() => new Module("彈藥庫存") { Sections = new[] { new SettingsSection("AmmoStock", Settings.Load) } };

        private const double Interval = 6.0;
        private const double JobLimit = 240.0;
        private const double ItemCooldown = 300.0;
        private const double MakeRetry = 120.0;
        /// <summary>A loaded box at least this many % below full gets topped up from a leftover.</summary>
        private const float TopUpGap = 10f;
        /// <summary>A spare at least this full may replace a spent box in a loader.</summary>
        private const float FreshShare = 90f;
        /// <summary>Things lying around (an empty crate, a finished box in the fabricator) are left this long first.</summary>
        private const double LooseGrace = 30.0;
        private const double LedgerInterval = 120.0;
        private const double ShortNoteInterval = 600.0;
        private const double RunningLimit = 300.0;

        private static readonly Identifier AmmoBoxTag = "ammobox".ToIdentifier();
        private static readonly Identifier CrateTag = "crate".ToIdentifier();
        private static readonly Identifier AmmoShelfTag = "ammoboxcontainer".ToIdentifier();
        private static readonly Identifier AmmoSourceTag = "turretammosource".ToIdentifier();
        private static readonly Identifier LoadItems = "loaditems".ToIdentifier();
        private static readonly Identifier CleanupItems = "cleanupitems".ToIdentifier();
        private static readonly Identifier WeaponsSkill = "weapons".ToIdentifier();

        /// <summary>All loaders of one kind (same loader item) on our turrets, and the boxes they take.</summary>
        private sealed class Kind
        {
            public Identifier Key;
            public string Name;
            public ImmutableHashSet<Identifier> Containable;
            public readonly List<ItemContainer> Loaders = new List<ItemContainer>();
            public int Slots;
            /// <summary>Boxes in these loaders with something left.</summary>
            public readonly List<Item> Loaded = new List<Item>();
            /// <summary>Boxes with something left anywhere else aboard (shelves, floor, a bot's hands).</summary>
            public readonly List<Item> Stored = new List<Item>();
            public float LoadedShare, StoredShare;
            public int Partial;
            /// <summary>Why no box could be made last time (null: not tried or fine).</summary>
            public string Missing;

            public float Target => Settings.Reserve * Slots;
            /// <summary>
            /// The loaders take this box (its identifier or one of its tags). 2.22.5 recheck 3 (r3a-4): plain loops, no
            /// allocation (vanilla's HasIdentifierOrTags enumerates through IEnumerable; same answer).
            /// </summary>
            public bool Takes(Item item)
            {
                if (Containable.Contains(item.Prefab.Identifier)) { return true; }
                foreach (var tag in Containable)
                {
                    if (item.HasTag(tag)) { return true; }
                }
                return false;
            }

            /// <summary>The loaders take boxes of this prefab (its identifier or one of its tags); no allocation (r3a-4).</summary>
            public bool Takes(ItemPrefab prefab)
            {
                if (Containable.Contains(prefab.Identifier)) { return true; }
                foreach (var tag in prefab.Tags)
                {
                    if (Containable.Contains(tag)) { return true; }
                }
                return false;
            }
        }

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveManager Manager;
            public AIObjective Objective;
            public string What;
            public Item Item;
            public double Since;
            public Action Done;
            /// <summary>2.21: its Errand lease expired (the bot hasn't been at it for the class's limit): settled as interrupted.</summary>
            public bool Lapsed;
            /// <summary>2.22.2 deep review 2: started after the battle (Cond.None): ended when that calm is over (<see cref="CalmOver"/>).</summary>
            public bool AfterBattle;
            /// <summary>2.22.5 recheck 4 (r4a-1): the kind a make is for (null: not a make).</summary>
            public Kind For;
            /// <summary>2.22.5 recheck 4 (r4a-1): a top-up, merge or collect: its <see cref="Item"/> is a box that may become a spare.</summary>
            public bool Feeds;
            /// <summary>2.22.7 (K4, jobswave2): the board lease it carries out (null: the old pick and its errand claim).</summary>
            public BoardLease Lease;
        }

        private sealed class Running
        {
            public Fabricator Fab;
            public FabricationRecipe Recipe;
            public Character Bot;
            public double Since;
            /// <summary>What was in the output when the batch started.</summary>
            public HashSet<Item> Before;
        }

        /// <summary>Boxes our batches produced, still waiting in a fabricator: collected without the usual wait.</summary>
        private static HashSet<Item> made => Mine.made;
        private static List<Kind> kinds => Mine.kinds;
        private static HashSet<Item> loaderItems => Mine.loaderItems;
        private static List<Item> empties => Mine.empties;
        private static Dictionary<Item, double> cooldown => Mine.cooldown;
        private static Dictionary<Item, double> seen => Mine.seen;
        private static Dictionary<Identifier, bool> takesBoxes => Mine.takesBoxes;
        private static ref Job job => ref Mine.job;
        private static ref Running running => ref Mine.running;
        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref double nextMake => ref Mine.nextMake;
        private static ref double lastLedgerAt => ref Mine.lastLedgerAt;
        private static ref double lastShortNote => ref Mine.lastShortNote;
        private static ref string lastLedger => ref Mine.lastLedger;
        private static ref bool outpostNoted => ref Mine.outpostNoted;

        public static void Reset()
        {
            ShortageText = null;
            kinds.Clear();
            loaderItems.Clear();
            empties.Clear();
            cooldown.Clear();
            seen.Clear();
            made.Clear();
            takesBoxes.Clear();
            job = null;
            running = null;
            nextUpdate = nextMake = lastLedgerAt = 0;
            lastShortNote = double.NegativeInfinity;
            lastLedger = null;
            outpostNoted = false;
            ResetBoard();
            ResetRows();
        }

        /// <summary>
        /// 2.22.2 review (spec-6, §19.4/§23.1 item 3, switch &lt;IncidentFixes checklist&gt;): the enemy vessel is held off or
        /// beaten (Contained, Recovered, or Closed: deep review 3, a won fight does not end the calm) and the board is calm
        /// (no enemy vessel open, no dead letter), though the enemy is still near enough for the combat flag: the keeper's jobs (making ammo from
        /// empty boxes among them) run again, as MedicalCrafting's do.
        /// </summary>
        private static bool AfterBattle() =>
            Fixes.IncidentChecklist.On && IncidentBook.Any(IncidentKind.EnemyVessel, IncidentState.Contained, IncidentState.Recovered, IncidentState.Closed) &&
            // 2.22.4 K2 (§3.3, <MachineFixes shipmode>): the ship mode's Quiet while it is live (no enemy vessel fighting, no
            // sub fire, undeferred breach or dead letter, not flooding), else the 2.22.3 calm (no enemy vessel open,
            // no dead letter; IncidentBook.Calm inlined at the 2.22.10 K1 merge, R39).
            (ShipMode.Live ? ShipMode.Quiet : !IncidentBook.Open(IncidentKind.EnemyVessel) && !WorkBoard.DeadLetterOpen());

        /// <summary>Every <see cref="Interval"/> s from <see cref="Gunnery.Update"/>, after the turrets were surveyed.</summary>
        public static void Update(Submarine mainSub, List<Gunnery.Gun> guns, double now)
        {
            if (!Settings.Enabled || now < nextUpdate) { return; }
            nextUpdate = now + Interval;
            try
            {
                Survey(guns, now);
                // 2.22.7 (K4, B13): each turret's ammunition row of the stock ledger.
                WriteTurretRows(guns);
                SettleJob(now);
                WatchRunning(now);
                Ledger(now);
                Shortages(now);
                if (job != null || CalmOver()) { return; }
                foreach (var item in cooldown.Where(p => now >= p.Value).Select(p => p.Key).ToList()) { cooldown.Remove(item); }
                // 2.22.7 (K4, jobswave2): on the board the keeper's job is offered (AmmoStock.Keeper.cs) and the grant runs the chain.
                if (KeeperOnBoard) { return; }
                // 2.22.9 recheck 2 (r2a-2): the old pick only with jobswave2 itself off (board off or isolated: vanilla).
                if (!ChoreBoard.OldPick) { return; }
                ChoreBoard.Ran(Chain(mainSub, now));
            }
            catch (Exception e) { ModLog.Error("AmmoStock.Update", e); }
        }

        /// <summary>The keeper's work, one job at a time, the most useful first (true: one started).</summary>
        private static bool Chain(Submarine mainSub, double now)
        {
            if (CollectMade(mainSub, now)) { return true; }
            // 2.22.2 (K4, ADDENDUM §3.4): with the board jobs on, the swaps are published (AmmoStock.Board) instead of picked here.
            if (Settings.TopUp && (TopUp(mainSub, now) || (!BoardJobs.On && Swap(mainSub, now)))) { return true; }
            if (Settings.Merge && Merge(mainSub, now)) { return true; }
            if (Settings.Make != "off" && Make(mainSub, now)) { return true; }
            if (ShelveEmpty(mainSub, now)) { return true; }
            return Settings.ScrapCrates && ScrapCrate(mainSub, now);
        }
    }
}
